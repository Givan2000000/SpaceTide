using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Rename
{
    [Flags]
    public enum FileFlags : byte
    {
        None = 0,
        /// <summary>Not in its folder any more.</summary>
        Gone = 1,
        /// <summary>In a place, or of a kind (a hidden file Windows uses), that is never renamed.</summary>
        Protected = 2,
        /// <summary>Only in the cloud: what it says of itself is not read, as reading it would download it.</summary>
        CloudOnly = 4,
        /// <summary>The size and last write time still belong to the scan that supplied this row.</summary>
        FromScan = 8,
        /// <summary>The folder itself was selected as a rename target.</summary>
        Directory = 16,
        /// <summary>The submitted path may be a file or folder. Its type is settled by the initial listing.</summary>
        TypeFromDisk = 32,
        /// <summary>A folder that only leads to another one.</summary>
        Link = 64,
    }

    /// <summary>One folder with files to rename in it, as it was last read from the disk.</summary>
    public sealed class RenameFolder
    {
        /// <summary>The whole path, as <see cref="System.IO.Path.GetDirectoryName(string)"/> gives it ("C:\Photos"; a drive is "C:\").</summary>
        public string Path = "";
        /// <summary>Its own name, for {folder}.</summary>
        public string Name { get => _name ??= FileTree.NameIn(Path.TrimEnd('\\')); set => _name = value; }
        string _name;
        /// <summary>What else is in it - every file and folder that is not in the list - in any case: these names are taken.</summary>
        public NameSet Others = NameSet.None;
        /// <summary>Why nothing in it is renamed (a protected place, or it cannot be read); null when its files can be.</summary>
        public string Why;

        /// <summary>How sure what the list says of it is (<see cref="FolderTrust"/>).</summary>
        internal FolderTrust Trust;
        /// <summary>What only the disk says of its items (when they were made) has been looked for.</summary>
        internal bool Filled;
        /// <summary>The scan it came from, and its number there (<see cref="ScannedFolders"/>); null: it was read from the disk.</summary>
        internal ScannedFolders Scan;
        internal int Number;

        public string PathOf(string name) => Path.EndsWith("\\", StringComparison.Ordinal) ? Path + name : Path + "\\" + name;

        /// <summary>The same folder at another path or with other names in it, as sure as this one.</summary>
        internal RenameFolder With(string path, NameSet others) =>
            new RenameFolder { Path = path, Others = others, Why = Why, Trust = Trust, Filled = Filled, Scan = Scan, Number = Number };
    }

    /// <summary>A folder as just read from the disk, to bring a list up to date with (<see cref="RenameList.Read"/>).</summary>
    public sealed class FolderRead
    {
        public string Path = "";
        internal string PreviousPath;
        /// <summary>Null: not there, or it may not be read.</summary>
        public List<FolderEntry> Entries;
        /// <summary>Why nothing in it may be renamed (a protected place); null when its files may be.</summary>
        public string Why;
        internal bool? KeepsIds;   // see FolderListing.List
    }

    /// <summary>
    /// What a folder, as it was just read, gives a list: every file in it, and those of its entries that join as
    /// rows of their own - the folders in it, or files picked one by one - named by their place in the read, so no
    /// path is put together for a row and taken apart again
    /// (<see cref="RenameList.With(IList{FolderPicks}, int, IList{FolderRead}, Func{string, string}, Func{string, string}, CancellationToken, RenameList.ImportProgress)"/>).
    /// </summary>
    public struct FolderPicks
    {
        public FolderRead Read;
        /// <summary>Every file of the folder is added.</summary>
        public bool AllFiles;
        /// <summary>Which of the read's <see cref="FolderRead.Entries"/> join as rows of their own, first to last; null: none.</summary>
        public int[] Entries;
    }

    /// <summary>
    /// The files of the Rename page: one set of arrays, a file per index, no object per file - so a few hundred
    /// thousand cost little, and the rules can run over them on all cores.  A list never changes once made: adding,
    /// removing, sorting and reading the disk again each give a new one, so a preview being worked out on another
    /// thread always sees one consistent list.
    /// </summary>
    public sealed partial class RenameList
    {
        public static readonly RenameList Empty = new RenameList(0);

        public readonly int Count;
        /// <summary>The name with its extension, as it is on the disk now.</summary>
        public readonly string[] Name;
        /// <summary>The folder it is in: an index into <see cref="Folders"/>.</summary>
        public readonly int[] Folder;
        public readonly long[] Size, Modified, Created, FileId;
        // NTFS change time also advances when an editor restores the last-write time.
        // Zero for links, which can point to different content without changing themselves.
        internal readonly long[] Changed;
        public readonly FileFlags[] Flags;
        /// <summary>The name it had before the last run renamed it (null: it was not): were that run undone, this is its name again.</summary>
        public readonly RareArray<string> Before;
        /// <summary>
        /// What each file says of itself (<see cref="FileTags"/>), read the first time a rule asks for it
        /// (<see cref="ReadTags"/>) - null until then.  The one part of a list that is filled in after it is made: each
        /// entry once, from nothing to the file's tags, so a plan on another thread sees an entry either read or not.
        /// A list made from this one keeps what was read of a file whose size and last change are the same.
        /// </summary>
        public readonly RareArray<FileTags> Tags;
        public RenameFolder[] Folders = new RenameFolder[0];

        RenameList(int count, string[] names = null, int[] folders = null)
        {
            Count = count;
            Name = names ?? new string[count];
            Folder = folders ?? new int[count];
            Size = new long[count];
            Modified = new long[count];
            Created = new long[count];
            FileId = new long[count];
            Changed = new long[count];
            Flags = new FileFlags[count];
            Before = new RareArray<string>(count);
            Tags = new RareArray<FileTags>(count);
        }

        public string PathOf(int i) => Folders[Folder[i]].PathOf(Name[i]);
        public bool IsDirectory(int i) => (Flags[i] & FileFlags.Directory) != 0;

        /// <summary>How many of the names are folders, counted once.</summary>
        public int Directories
        {
            get
            {
                if (_directories >= 0) return _directories;
                int count = 0;
                foreach (var flags in Flags)
                    if ((flags & FileFlags.Directory) != 0) count++;
                return _directories = count;
            }
        }
        int _directories = -1;

        // Both the original names and their order within each folder are fixed for this
        // list. Reuse them across rule edits. Publish only a complete index after cancellation.
        sealed class NameIndex
        {
            internal int[] Hashes, First, Next;
        }
        volatile NameIndex _index;

        internal (int[] Hashes, int[] First, int[] Next) IndexNames(CancellationToken ct)
        {
            var index = _index;
            if (index != null) return (index.Hashes, index.First, index.Next);
            var first = new int[Folders.Length];
            var next = new int[Count];
            for (int f = 0; f < first.Length; f++) first[f] = -1;
            for (int i = Count - 1; i >= 0; i--)
            {
                if ((i & 4095) == 0) ct.ThrowIfCancellationRequested();
                int f = Folder[i];
                next[i] = first[f];
                first[f] = i;
            }
            var hashes = new int[Count];
            var names = Name;
            if (Count < 20000)
                for (int i = 0; i < hashes.Length; i++) hashes[i] = NameComparer.Hash(names[i]);
            else Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, Count, 4096),
                new ParallelOptions { CancellationToken = ct }, range =>
                {
                    for (int i = range.Item1; i < range.Item2; i++) hashes[i] = NameComparer.Hash(names[i]);
                });
            _index = new NameIndex { Hashes = hashes, First = first, Next = next };
            return (hashes, first, next);
        }

        // Appending and refreshing leave the old rows in place. Copy whole columns in
        // stoppable blocks, including the optional columns only when they were filled.
        const int CopyBlock = 65536;

        // Moving a long run of rows means copying tens of megabytes of columns.
        // Give each worker disjoint destinations. Keep short runs allocation-free.
        void CopyRowsTo(RenameList list, Columns rows, CancellationToken ct, int start = 0, int at = 0, int count = -1)
        {
            if (count < 0) count = Count;
            if (count < 4 * CopyBlock) CopyRun(list, rows, ct, start, at, count);
            else CopyBlocks(list, rows, ct, start, at, count);
        }

        void CopyBlocks(RenameList list, Columns rows, CancellationToken ct, int start, int at, int count)
        {
            var options = new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = 8 };
            Parallel.For(0, 1 + (count - 1) / CopyBlock, options, i =>
            {
                int offset = i * CopyBlock;
                CopyRun(list, rows, ct, start + offset, at + offset, Math.Min(CopyBlock, count - offset));
            });
        }

        void CopyRun(RenameList list, Columns rows, CancellationToken ct, int start, int at, int count)
        {
            while (count > 0)
            {
                ImportPoint(ct);
                int length = Math.Min(CopyBlock, count);
                Array.Copy(rows.Name, start, list.Name, at, length);
                Array.Copy(Folder, start, list.Folder, at, length);
                Array.Copy(rows.Size, start, list.Size, at, length);
                Array.Copy(rows.Modified, start, list.Modified, at, length);
                Array.Copy(rows.Created, start, list.Created, at, length);
                Array.Copy(rows.FileId, start, list.FileId, at, length);
                Array.Copy(rows.Changed, start, list.Changed, at, length);
                Array.Copy(rows.Flags, start, list.Flags, at, length);
                rows.Before?.CopyTo(list.Before, start, at, length);
                rows.Tags.CopyTo(list.Tags, start, at, length);
                if (AddedWith != null) Array.Copy(AddedWith, start, list.AddedWith, at, length);
                if (_addedAt != null) Array.Copy(_addedAt, start, list._addedAt, at, length);
                start += length;
                at += length;
                count -= length;
            }
        }

        void CopyTo(int from, RenameList to, int at)
        {
            to.Name[at] = Name[from];
            to.Folder[at] = Folder[from];
            to.Size[at] = Size[from];
            to.Modified[at] = Modified[from];
            to.Created[at] = Created[from];
            to.FileId[at] = FileId[from];
            to.Changed[at] = Changed[from];
            to.Flags[at] = Flags[from];
            to.Before[at] = Before[from];
            to.Tags[at] = Tags[from];
            if (AddedWith != null) to.AddedWith[at] = AddedWith[from];
            if (_addedAt != null) to._addedAt[at] = _addedAt[from];
        }

        // ------------------------------------------------------------------ what the files say of themselves

#if TESTS
        /// <summary>How many files still have to be read for what they say of themselves (files that are gone are not).</summary>
        public int TagsToRead()
        {
            int n = 0;
            for (int i = 0; i < Count; i++)
                if (Tags[i] == null && (Flags[i] & (FileFlags.Gone | FileFlags.Directory)) == 0) n++;
            return n;
        }
#endif

        /// <summary>
        /// Reads what every file not read yet says of itself, several at a time.  A file of a kind that keeps no such
        /// notes is not opened, and one only in the cloud is not read (it would be downloaded).  <paramref name="done"/>
        /// is told how many have been read, now and then, from the threads that read them.
        /// </summary>
        public void ReadTags(CancellationToken ct = default(CancellationToken), Action<int> done = null) =>
            ReadTags(ct, null, null, done);

        internal void ReadTags(CancellationToken ct, FileState[] state, RenamePlan.TagPreview preview, Action<int> done = null)
        {
            var todo = new List<int>();
            // A full tag read primes all supported types. A live preview can leave unrelated
            // types unread until a rule asks for them. Never cache those as missing.
            var sources = preview?.Sources ?? FileTags.Sources.All;
            int sample = preview?.SampleSize ?? 0;
            for (int i = 0; i < Count; i++)
            {
                if ((i & 4095) == 0) ct.ThrowIfCancellationRequested();
                if ((Tags[i] != null && sample == 0 && i != preview?.First) || (state != null && state[i] != FileState.Ready) ||
                    (Flags[i] & (FileFlags.Gone | FileFlags.Directory)) != 0) continue;
                if ((Flags[i] & FileFlags.CloudOnly) != 0) Tags[i] = FileTags.InCloud;
                else
                {
                    var source = FileTags.SourceOf(Name[i]);
                    if (source == FileTags.Sources.None) Tags[i] = FileTags.None;
                    else if ((sources & source) != 0)
                    {
                        // Count cached entries too. Editing a template must not open another
                        // batch on every keystroke. A click can request one other example.
                        bool inSample = sample > 0 && i >= preview.PageStart;
                        if (inSample) sample--;
                        if (inSample || (preview?.SampleSize > 0 && i == preview.First)) preview.Sampled++;
                        if (Tags[i] != null) continue;
                        if (preview?.SampleSize > 0 && !inSample && i != preview.First)
                        {
                            state[i] = FileState.Pending;
                            preview.Pending++;
                        }
                        else todo.Add(i);
                    }
                }
            }
            bool photoBatch = preview != null && (sources & FileTags.Sources.Photo) != 0;
            bool rotating = photoBatch && todo.Count >= 512 && OnOneHardDisk(todo);
            EmptyPhotoCache cache = null;
            // On SSDs the cost of opening and hashing a cache exceeds a few hundred short reads.
            if (photoBatch && preview.PhotoCacheMinimum is int minimum && (rotating || todo.Count >= minimum))
            {
                cache = new EmptyPhotoCache(todo.Count);
                cache.Filter(this, todo, ct);
            }
            if (todo.Count == 0)
            {
                if (done != null) done(0);
                return;
            }
            int start = 0;
            if (preview != null)
            {
                start = todo.BinarySearch(preview.First);
                if (start < 0) start = ~start;
                if (start == todo.Count) start = 0;
                preview.Total = todo.Count;
            }
            // Take adjacent files together, starting at the page in view. Static partitions
            // would send a spinning disk to widely separated folders for every group of reads.
            int next = -1, read = 0;
            void Worker(int worker)
            {
                int position;
                while ((position = Interlocked.Increment(ref next)) < todo.Count)
                {
                    ct.ThrowIfCancellationRequested();
                    int at = position + start;
                    if (at >= todo.Count) at -= todo.Count;
                    int i = todo[at];
                    Tags[i] = FileTags.Read(PathOf(i), Size[i], out bool empty);
                    if (empty) cache?.Remember(at);
                    if (preview != null)
                    {
                        Interlocked.Increment(ref preview.Read);
                        if (position == 0) preview.FirstRead(i);
                    }
                    if (done != null)
                    {
                        int now = Interlocked.Increment(ref read);
                        if ((now & 63) == 0) done(now);
                    }
                }
            }
            int workers = Math.Min(todo.Count, Math.Min(8, Environment.ProcessorCount));
            // A hard disk can reorder a queue of short header reads to catch sectors as they pass.
            // Keep the list order and the smaller pool for samples, mixed drives, shares and SSDs.
            if (rotating && todo.Count >= 256 && sources == (FileTags.Sources.Photo | FileTags.Sources.Video))
                workers = 32;
            if (workers == 1) Worker(0);
            else Parallel.For(0, workers, new ParallelOptions { CancellationToken = ct }, Worker);
            cache?.Save();
            done?.Invoke(read);
        }

        bool OnOneHardDisk(List<int> files)
        {
            string first = Folders[Folder[files[0]]].Path;
            if (first.Length < 3 || first[1] != ':' || first[2] != '\\') return false;
            string root = first.Substring(0, 3);
            if (Native.GetDriveTypeW(root) != 3) return false;
            foreach (int i in files)
                if (!Folders[Folder[i]].Path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false;
            return VolumeInfo.Query(root).SeekPenalty == true;
        }

        // ------------------------------------------------------------------ reading the disk

        // One import or refresh. Disk reads can overlap preparation of the scan names.
        internal sealed class ImportProgress
        {
            internal int Grouped, Candidates, Prepared, FoldersTotal, FoldersRead, FoldersChecked;
        }

        static void ImportPoint(CancellationToken ct)
        {
            WorkPause.Point(ct);
            ct.ThrowIfCancellationRequested();
        }

        /// <summary>
        /// Lists these folders, several at a time: what is in each, and whether its files may be renamed at all
        /// (<paramref name="isProtected"/> answers for a file's whole path; null when it may). Only rules using
        /// embedded details need to open individual files for the preview.
        /// </summary>
        public static List<FolderRead> Read(IList<string> folders, Func<string, string> isProtected, CancellationToken ct) =>
            ReadBatch(folders, isProtected, ct, null);

        static List<FolderRead> ReadBatch(IList<string> folders, Func<string, string> isProtected, CancellationToken ct, ImportProgress progress, bool? keepsIds = null, Func<string, int> limit = null)
        {
            if (progress != null) Volatile.Write(ref progress.FoldersTotal, folders.Count);
            var reads = new FolderRead[folders.Count];
            void One(int i, IntPtr buffer)
            {
                ImportPoint(ct);
                bool? keeps = keepsIds;
                var entries = FolderListing.List(folders[i], buffer, ct, ref keeps, limit?.Invoke(folders[i]) ?? int.MaxValue);
                reads[i] = new FolderRead { Path = folders[i], Entries = entries, KeepsIds = keeps, Why = isProtected?.Invoke(new RenameFolder { Path = folders[i] }.PathOf("x")) };
                if (progress != null) Interlocked.Increment(ref progress.FoldersRead);
            }
            if (folders.Count < 4)
                for (int i = 0; i < folders.Count; i++) One(i, IntPtr.Zero);
            else Parallel.For(0, folders.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount), CancellationToken = ct },
                FolderListing.AllocateBuffer, (i, _, buffer) => { One(i, buffer); return buffer; }, Marshal.FreeHGlobal);
            ImportPoint(ct);
            return reads.ToList();
        }

#if TESTS
        /// <summary>
        /// A folder's files as they are on the disk, with those of its sub folders if asked: every folder read, to be
        /// added with <see cref="With(IList{FolderRead}, bool, Func{string, string}, int)"/>.  Folders that are links
        /// are not gone into, and Windows' hidden system folders are left out.  Stops once <paramref name="max"/>
        /// files are found (<paramref name="more"/> then says so).
        /// </summary>
        public static List<FolderRead> ReadTree(string folder, bool subfolders, Func<string, string> isProtected, int max, out bool more, CancellationToken ct)
        {
            more = false;
            var reads = new List<FolderRead>();
            var todo = new Stack<string>();
            todo.Push(folder.Length > 3 ? folder.TrimEnd('\\') : folder);
            int files = 0;
            while (todo.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                if (files >= max)
                {
                    more = true;
                    break;
                }
                var r = Read(new[] { todo.Pop() }, isProtected, ct)[0];
                if (r.Entries == null) continue;
                reads.Add(r);
                var at = new RenameFolder { Path = r.Path };
                var below = new List<string>();
                foreach (var e in r.Entries)
                {
                    if (!e.IsFolder) files++;
                    else if (subfolders && !e.IsLink && !e.IsHiddenSystem) below.Add(e.Name);
                }
                // the folder's own files first, then its sub folders in File Explorer's order
                below.Sort(Organize.Organizer.LogicalComparer.Instance);
                for (int k = below.Count - 1; k >= 0; k--) todo.Push(at.PathOf(below[k]));
            }
            return reads;
        }
#endif

        /// <summary>
        /// A folder with everything below it, as <see cref="ReadTree"/> gives it with no limit, for a tree of any
        /// size: the folders of one depth are listed several at a time.  The result is in the same order - a folder,
        /// then each of its sub folders with all below it, in File Explorer's order - so files join the list as they
        /// did.  <paramref name="found"/> hears how many entries each depth held, as it is read.
        /// </summary>
        public static List<FolderRead> ReadWhole(string folder, bool subfolders, Func<string, string> isProtected, CancellationToken ct, Action<int> found = null)
        {
            var reads = new List<FolderRead>();
            var firstBelow = new List<int>();   // where each folder's sub folders are in the list, and how many
            var countBelow = new List<int>();
            var level = new List<string> { folder.Length > 3 ? folder.TrimEnd('\\') : folder };
            var logical = Organize.Organizer.LogicalComparer.Instance;
            bool? keepsIds = null;   // asked in the first folder: from there on it stays on one drive
            while (level.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var batch = ReadBatch(level, isProtected, ct, null, keepsIds);
                keepsIds = batch[0].KeepsIds;
                int nextStart = reads.Count + batch.Count, entries = 0;
                // Each folder's sub folders, in File Explorer's order, as whole paths: worked out on all cores, as the
                // order of a wide folder's names is the slow part of what is left once the disk has answered.
                var below = subfolders ? new string[batch.Count][] : null;
                void Below(int i)
                {
                    var r = batch[i];
                    if (r.Entries == null) return;
                    List<string> names = null;
                    foreach (var e in r.Entries)
                        if (e.IsFolder && !e.IsLink && !e.IsHiddenSystem) (names ??= new List<string>()).Add(e.Name);
                    if (names == null) return;
                    // NTFS often returns numbered folders in logical order already. Preserve the
                    // existing sort for ties too, since their order affects numbering.
                    for (int j = 1; j < names.Count; j++)
                        if (logical.Compare(names[j - 1], names[j]) >= 0) { names.Sort(logical); break; }
                    var at = new RenameFolder { Path = r.Path };
                    var paths = new string[names.Count];
                    for (int k = 0; k < paths.Length; k++) paths[k] = at.PathOf(names[k]);
                    var rules = IgnoredPaths.Current;
                    below[i] = rules.Below(r.Path) ? Array.FindAll(paths, path => !rules.Hides(path)) : paths;
                }
                if (below != null)
                {
                    if (batch.Count < 64)
                        for (int i = 0; i < batch.Count; i++) Below(i);
                    else Parallel.For(0, batch.Count, new ParallelOptions { CancellationToken = ct }, Below);
                }
                var next = new List<string>();
                for (int i = 0; i < batch.Count; i++)
                {
                    var r = batch[i];
                    reads.Add(r);
                    firstBelow.Add(nextStart + next.Count);
                    if (r.Entries != null) entries += r.Entries.Count;
                    var paths = below?[i];
                    if (paths != null) next.AddRange(paths);
                    countBelow.Add(paths?.Length ?? 0);
                }
                found?.Invoke(entries);
                level = next;
            }
            var ordered = new List<FolderRead>(reads.Count);
            var todo = new Stack<int>();
            todo.Push(0);
            while (todo.Count > 0)
            {
                int i = todo.Pop();
                if (reads[i].Entries != null) ordered.Add(reads[i]);
                for (int k = countBelow[i] - 1; k >= 0; k--) todo.Push(firstBelow[i] + k);
            }
            return ordered;
        }

        // ------------------------------------------------------------------ new lists from this one

#if TESTS
        /// <summary>How many paths were handed to .NET to say which folder they are in: a fixture counts that a
        /// path written the usual way is not.</summary>
        internal static int WorkedOut;
#endif

        static readonly char[] Slashes = { '\\', '/' };

        /// <summary>
        /// This list with files added by their paths (those already in it are not added twice) - at most
        /// <paramref name="max"/> files in all.  The folders of the new files still have to be read:
        /// <see cref="With(IList{FolderRead}, bool, Func{string, string}, int)"/>.
        /// </summary>
        public RenameList Plus(IEnumerable<string> paths, int max, out int added, bool allowDirectories = false) =>
            Plus(paths, max, out added, allowDirectories, CancellationToken.None);

        internal RenameList Plus(IEnumerable<string> paths, int max, out int added, bool allowDirectories, CancellationToken ct)
        {
            ImportPoint(ct);
            var folderIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var folders = new List<RenameFolder>(Folders);
            for (int f = 0; f < Folders.Length; f++) folderIndex[Folders[f].Path] = f;
            int supplied = paths is ICollection<string> input ? input.Count : 0;
            int capacity = max > Count ? Math.Min(supplied, max - Count) : 0;
            var have = new HashSet<(int, string)>(capacity, new InFolder());
            var checkedFolders = new bool[Folders.Length];
            var names = new List<string>(capacity);
            var into = new List<int>(capacity);
            // Which folder a path is in, and its name there, is what System.IO.Path says. Asking it is the slow part
            // of this loop, and for a path written the usual way the answer is the path cut at its last backslash
            // (PlainPath). The files of one folder come one after another, so a path written like the one before it
            // up to that backslash is in the same folder, and is not even looked up.
            string lastPath = null;
            int lastCut = -1, lastFolder = -1;
            int examined = 0;
            foreach (string original in paths)
            {
                if ((examined++ & 4095) == 0) ImportPoint(ct);
                if (Count + names.Count >= max) break;
                if (string.IsNullOrEmpty(original)) continue;
                string path = allowDirectories ? original.TrimEnd(Slashes) : original;
                string name;
                int f, cut = path == null ? -1 : path.LastIndexOf('\\');
                if (cut >= 2 && cut == lastCut && string.CompareOrdinal(path, 0, lastPath, 0, cut) == 0 && PlainName(path, cut + 1))
                {
                    name = path.Substring(cut + 1);
                    f = lastFolder;
                }
                else
                {
                    string dir;
                    bool plain = cut >= 2 && PlainPath(path);
                    if (plain)
                    {
                        dir = path.Substring(0, cut == 2 ? 3 : cut);   // a drive's own folder is "C:\"
                        name = path.Substring(cut + 1);
                    }
                    else
                    {
#if TESTS
                        System.Threading.Interlocked.Increment(ref WorkedOut);
#endif
                        try
                        {
                            if (allowDirectories && (path.Length <= 2 || !System.IO.Path.IsPathRooted(path))) continue;
                            dir = System.IO.Path.GetDirectoryName(path);
                            name = System.IO.Path.GetFileName(path);
                        }
                        catch (ArgumentException) { continue; }
                        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(name)) continue;
                    }
                    if (!folderIndex.TryGetValue(dir, out f))
                    {
                        f = folders.Count;
                        folderIndex[dir] = f;
                        folders.Add(new RenameFolder { Path = dir, Name = System.IO.Path.GetFileName(dir.TrimEnd('\\')) });
                    }
                    if (plain || (cut >= 2 && PlainName(path, cut + 1)))
                    {
                        lastPath = path;
                        lastCut = cut;
                        lastFolder = f;
                    }
                    else lastPath = null;
                }
                // A drop in a new folder cannot duplicate a row. For a folder already
                // in the list, seed the set once, from just that folder's rows.
                if (f < checkedFolders.Length && !checkedFolders[f])
                {
                    var (hashes, first, next) = IndexNames(ct);
                    int visited = 0;
                    // For a few paths, checking the cached hashes is cheaper than
                    // making a set of all the files in a large folder.
                    if (supplied > 0 && supplied <= 4)
                    {
                        int hash = NameComparer.Hash(name), i = first[f];
                        for (; i >= 0; i = next[i])
                        {
                            if ((visited++ & 4095) == 0) ImportPoint(ct);
                            if (hashes[i] == hash && NameComparer.Instance.Equals(Name[i], name)) break;
                        }
                        if (i >= 0) continue;
                    }
                    else
                    {
                        checkedFolders[f] = true;
                        for (int i = first[f]; i >= 0; i = next[i])
                        {
                            if ((visited++ & 4095) == 0) ImportPoint(ct);
                            have.Add((f, Name[i]));
                        }
                    }
                }
                if (!have.Add((f, name))) continue;
                names.Add(name);
                into.Add(f);
            }
            added = names.Count;
            if (added == 0) return this;
            var list = Sized(Count + added);
            list.Folders = folders.ToArray();
            CopyRowsTo(list, Own, ct);
            for (int k = 0; k < added; k += 65536)
            {
                ImportPoint(ct);
                int length = Math.Min(65536, added - k);
                names.CopyTo(k, list.Name, Count + k, length);
                into.CopyTo(k, list.Folder, Count + k, length);
                if (allowDirectories)
                    for (int i = Count + k; i < Count + k + length; i++) list.Flags[i] = FileFlags.TypeFromDisk;
            }
            return list;
        }

        // A character that divides a path, or that a name may not hold.
        static bool NotInAName(char c) => c < ' ' || c == '/' || c == ':' || c == '"' || c == '<' || c == '>' || c == '|' || c == '*' || c == '?';

        /// <summary>
        /// Whether the name from <paramref name="start"/> to the end of the path is written the usual way, so that
        /// System.IO.Path gives the path's folder as the text before the name, whatever the name: no character that
        /// divides a path or that a name may not hold, no dot or space at its end, and not so long that .NET
        /// refuses the path. Anything else is left to System.IO.Path.
        /// </summary>
        static bool PlainName(string path, int start)
        {
            int end = path.Length, length = end - start;
            if (length <= 0 || length > 250 || end >= 32000) return false;
            char last = path[end - 1];
            if (last == '.' || last == ' ') return false;
            for (int i = start; i < end; i++)
                if (NotInAName(path[i])) return false;
            return true;
        }

        /// <summary>
        /// Whether a whole path is written the usual way: a drive letter, a colon, and names as
        /// <see cref="PlainName"/> wants them with one backslash before each ("C:\Photos\2024\IMG_1.jpg"). Its folder
        /// is then the text before its last backslash and its name the text after it, which is what System.IO.Path
        /// says too - a fixture holds the two against each other.
        /// </summary>
        static bool PlainPath(string path)
        {
            int end = path.Length;
            if (end < 4 || end >= 32000 || path[1] != ':' || path[2] != '\\') return false;
            int drive = path[0] | 0x20;   // an ASCII letter in lower case
            if (drive < 'a' || drive > 'z') return false;
            int start = 3;
            for (int i = 3; ; i++)
            {
                if (i < end && path[i] != '\\')
                {
                    if (NotInAName(path[i])) return false;
                    continue;
                }
                int length = i - start;
                if (length == 0 || length > 250) return false;
                char last = path[i - 1];
                if (last == '.' || last == ' ') return false;
                if (i == end) return true;
                start = i + 1;
            }
        }

        /// <summary>Whether a folder's path is written the usual way - a drive ("C:\"), or what <see cref="PlainPath"/>
        /// takes: a name written the usual way put after it is then a path that System.IO.Path cuts back into the two.</summary>
        static bool PlainFolder(string path) =>
            path.Length == 3 ? path[1] == ':' && path[2] == '\\' && (uint)((path[0] | 0x20) - 'a') <= 25 : PlainPath(path);

        // A large drop usually comes from one folder. Its listing answers both questions:
        // are these all files, and what else is there? Only use it for exact, ordinary
        // file names. A directory, link or missing name needs the usual individual check.
        // Return exceptions in inspect if supplied. A preliminary check only needs
        // names. Only complete, fresh reads can be passed on to the preview at Add.
        internal static List<FolderRead> DroppedFiles(IList<string> paths, CancellationToken ct = default,
            HashSet<string> inspect = null, bool namesOnly = false, (long Size, long Modified)[] details = null)
        {
            if (paths.Count < 32) return null;
            var wanted = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            string last = null;
            int lastCut = -1;
            Dictionary<string, int> files = null;
            int checkedPaths = 0;
            foreach (string path in paths)
            {
                if ((checkedPaths++ & 4095) == 0) ct.ThrowIfCancellationRequested();
                if (path == null) return null;
                int cut = path.LastIndexOf('\\');
                if (last != null && cut == lastCut && string.CompareOrdinal(last, 0, path, 0, cut) == 0)
                {
                    if (!PlainName(path, cut + 1)) return null;
                }
                else
                {
                    if (!PlainPath(path)) return null;
                    string folder = path.Substring(0, cut == 2 ? 3 : cut);
                    if (!wanted.TryGetValue(folder, out files))
                    {
                        if (wanted.Count >= paths.Count / 8) return null;
                        wanted.Add(folder, files = new Dictionary<string, int>(StringComparer.Ordinal));
                    }
                    last = path;
                    lastCut = cut;
                }
                files[path.Substring(cut + 1)] = checkedPaths - 1;
            }
            // Bound a preliminary read by the number picked in that folder.
            // A sparse selection in one need not rule out a full listing of another.
            var reads = namesOnly
                ? ReadBatch(wanted.Keys.ToArray(), null, ct, null, false, folder => (int)Math.Min(int.MaxValue, 4L * wanted[folder].Count))
                : Read(wanted.Keys.ToArray(), Safety.CannotRenameFile, ct);
            foreach (var read in reads)
            {
                var names = wanted[read.Path];
                if (read.Entries != null)
                    foreach (var entry in read.Entries)
                    {
                        if ((checkedPaths++ & 4095) == 0) ct.ThrowIfCancellationRequested();
                        if (entry.IsFolder || entry.IsLink) continue;
                        if (details != null && names.TryGetValue(entry.Name, out int i))
                            details[i] = (entry.Size, entry.Modified);
                        names.Remove(entry.Name);
                    }
                if (names.Count == 0) continue;
                if (inspect == null)
                {
                    if (details == null) return null;
                    continue;
                }
                foreach (string name in names.Keys)
                {
                    if ((checkedPaths++ & 4095) == 0) ct.ThrowIfCancellationRequested();
                    inspect.Add(FileTree.Join(read.Path, name));
                }
            }
            return reads;
        }

        // Only used on a new list that has not been published to the preview.
        // known: folders read a moment ago (to count what a dropped folder holds). They are not read again.
        // later: those of them whose files With() adds right after this. It checks their rows too, so they wait for it.
        internal void ReadAdded(int before, Func<string, string> protect, Func<string, string> protectDirectory, CancellationToken ct,
            IList<FolderRead> known = null, IList<FolderRead> later = null, ImportProgress progress = null)
        {
            var touched = new HashSet<int>();
            for (int i = before; i < Count; i++)
            {
                if ((i & 4095) == 0) ImportPoint(ct);
                touched.Add(Folder[i]);
            }
            List<FolderRead> reads;
            if (known == null || known.Count == 0)
            {
                var paths = new List<string>(touched.Count);
                var distinct = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (int f in touched)
                {
                    ImportPoint(ct);
                    if (distinct.Add(Folders[f].Path)) paths.Add(Folders[f].Path);
                }
                reads = ReadBatch(paths, protect, ct, progress);
            }
            else reads = Held(touched, known, later, protect, ct);
            if (reads.Count == 0) return;   // nothing to bring up to date here: what waits is checked by the With() that follows
            ReadFolders(reads, false, protect, int.MaxValue, protectDirectory, reuseArrays: true, ct: ct, progress: progress);
        }

        // The reads to check these folders' rows against, from the ones held: none for a folder whose read waits for
        // With(), and a read from the disk for a folder nobody read.
        // The folders to check are fewer than the reads held - a deep folder's reads are all held, and only those
        // with rows of their own are checked - so it is the folders that are indexed, and each read is looked up
        // once, by its exact spelling. A read nearly always spells its folder as the list does; only for folders not
        // found that way are the reads looked through again whatever the capitals, those with a path as long.
        List<FolderRead> Held(HashSet<int> touched, IList<FolderRead> known, IList<FolderRead> later, Func<string, string> protect, CancellationToken ct)
        {
            var paths = new List<string>(touched.Count);
            var at = new Dictionary<string, int>(touched.Count, StringComparer.Ordinal);
            foreach (int f in touched)
            {
                at[Folders[f].Path] = paths.Count;
                paths.Add(Folders[f].Path);
            }
            var found = new FolderRead[paths.Count];
            var waits = new bool[paths.Count];
            int open = paths.Count;   // folders with no read yet
            if (later != null)
                for (int r = 0; r < later.Count && open > 0; r++)
                    if (at.TryGetValue(later[r].Path, out int p) && !waits[p])
                    {
                        waits[p] = true;
                        open--;
                    }
            for (int r = 0; r < known.Count && open > 0; r++)
                if (at.TryGetValue(known[r].Path, out int p) && !waits[p] && found[p] == null)
                {
                    found[p] = known[r];
                    open--;
                }
            if (open > 0)
            {
                var others = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                var lengths = new HashSet<int>();
                for (int p = 0; p < paths.Count; p++)
                    if (!waits[p] && found[p] == null)
                    {
                        others[paths[p]] = p;
                        lengths.Add(paths[p].Length);
                    }
                if (later != null)
                    foreach (var read in later)
                        if (lengths.Contains(read.Path.Length) && others.TryGetValue(read.Path, out int p)) waits[p] = true;
                foreach (var read in known)
                    if (lengths.Contains(read.Path.Length) && others.TryGetValue(read.Path, out int p) && found[p] == null) found[p] = read;
            }
            var reads = new List<FolderRead>();
            List<string> unread = null;
            for (int p = 0; p < paths.Count; p++)
                if (waits[p]) continue;
                else if (found[p] != null) reads.Add(found[p]);
                else (unread ??= new List<string>()).Add(paths[p]);
            if (unread != null) reads.AddRange(Read(unread, protect, ct));
            return reads;
        }

        sealed class InFolder : IEqualityComparer<(int Folder, string Name)>
        {
            public bool Equals((int Folder, string Name) a, (int Folder, string Name) b) => a.Folder == b.Folder && NameComparer.Instance.Equals(a.Name, b.Name);
            public int GetHashCode((int Folder, string Name) x) => NameComparer.Instance.GetHashCode(x.Name) * 31 + x.Folder;
        }

        /// <summary>
        /// This list brought up to date with what was just read from the disk: sizes and dates as they are now, the
        /// other names in each folder, files that are gone marked so - and a file that has its earlier name again (a
        /// run was undone) listed under it.  With <paramref name="addFiles"/>, every file of the folders read that is
        /// not in the list yet is added (a folder was chosen), up to <paramref name="max"/> in all.
        /// </summary>
        public RenameList With(IList<FolderRead> reads, bool addFiles, Func<string, string> isProtected, int max = int.MaxValue,
            Func<string, string> protectDirectory = null) => ReadFolders(reads, addFiles, isProtected, max, protectDirectory, reuseArrays: false);

        internal RenameList AddFiles(IList<FolderRead> reads, Func<string, string> protect, Func<string, string> protectDirectory, CancellationToken ct) =>
            ReadFolders(reads, true, protect, int.MaxValue, protectDirectory, reuseArrays: false, ct: ct);

#if TESTS
        /// <summary>How often what folders gave was added by whole paths after all: a fixture counts that the usual
        /// folder is not, and that an odd one is.</summary>
        internal static int LongWay;
#endif

        /// <summary>
        /// This list with what folders just read give it: the entries picked from them as rows of their own, in the
        /// order handed over, then every file of the folders that give all of theirs.  It is the list their whole
        /// paths give (<see cref="Plus"/>, then the folders read) - the rows, their order and the folders - made
        /// from the reads themselves: a row's folder is its read's, and its name is the entry's.
        /// <paramref name="fresh"/> is the first row that joined just now, on a list not shown yet: such rows are
        /// checked with their folder here.  <paramref name="known"/> holds every folder read, for the long way.
        /// </summary>
        internal RenameList With(IList<FolderPicks> parts, int fresh, IList<FolderRead> known, Func<string, string> isProtected,
            Func<string, string> protectDirectory, CancellationToken ct, ImportProgress progress = null)
        {
            if (parts.Count == 0) return this;
            var reads = new FolderRead[parts.Count];
            for (int k = 0; k < reads.Length; k++) reads[k] = parts[k].Read;
            if (progress != null)
            {
                Volatile.Write(ref progress.FoldersRead, reads.Length);
                Volatile.Write(ref progress.FoldersTotal, reads.Length);
            }
            return ReadFolders(reads, true, isProtected, int.MaxValue, protectDirectory, reuseArrays: false, parts, fresh, ct, progress)
                ?? ByPaths(parts, fresh, known, isProtected, protectDirectory, ct);
        }

        /// <summary>
        /// The long way to the same list, which was the only way: every picked entry joins by its whole path, the
        /// folders touched are checked against the reads held, and the files are added.  Taken where the short way
        /// cannot say what System.IO.Path would make of a path (a share, a name ending in a dot), and for a folder
        /// handed over twice.
        /// </summary>
        internal RenameList ByPaths(IList<FolderPicks> parts, int fresh, IList<FolderRead> known, Func<string, string> isProtected,
            Func<string, string> protectDirectory, CancellationToken ct)
        {
#if TESTS
            Interlocked.Increment(ref LongWay);
#endif
            var paths = new List<string>();
            var whole = new List<FolderRead>();
            foreach (var part in parts)
            {
                ImportPoint(ct);
                if (part.AllFiles) whole.Add(part.Read);
                if (part.Entries == null || part.Read.Entries == null) continue;
                var at = new RenameFolder { Path = part.Read.Path };
                foreach (int k in part.Entries) paths.Add(at.PathOf(part.Read.Entries[k].Name));
            }
            var list = paths.Count > 0 ? Plus(paths, int.MaxValue, out _, allowDirectories: true, ct) : this;
            if (list.Count > fresh) list.ReadAdded(fresh, isProtected, protectDirectory, ct, known, whole);
            return whole.Count > 0 ? list.AddFiles(whole, isProtected, protectDirectory, ct) : list;
        }

        /// <summary>
        /// The entries picked from a read that join the list, as their paths would have: not one whose name the list
        /// has in that folder already (<paramref name="mine"/>: its rows there), and each name once.  Null: one of
        /// them has a path only System.IO.Path can cut.  <paramref name="twice"/>: the entries by their names, where
        /// the folder holds a name twice.
        /// </summary>
        static int[] Picked(FolderRead r, int[] picks, List<int> mine, string[] name, Dictionary<string, int> twice)
        {
            if (!PlainFolder(r.Path)) return null;
            HashSet<string> have = null;
            if (mine != null)
            {
                have = new HashSet<string>(NameComparer.Instance);
                foreach (int i in mine) have.Add(name[i]);
            }
            var given = new bool[r.Entries.Count];
            var rows = new int[picks.Length];
            int taken = 0;
            foreach (int pick in picks)
            {
                string own = (uint)pick < (uint)r.Entries.Count ? r.Entries[pick].Name : null;
                if (own == null || !PlainName(own, 0) || r.Path.Length + own.Length >= 31999) return null;
                if (have != null && have.Contains(own)) continue;
                int k = twice != null ? twice[own] : pick;
                if (given[k]) continue;
                given[k] = true;
                rows[taken++] = pick;
            }
            if (taken < rows.Length) Array.Resize(ref rows, taken);
            return rows;
        }

        /// <summary>
        /// ... and each is then checked as a row of its name is, after the rows the list had: it is the entry of that
        /// name, unless a row before it took that entry - then it is not found again (its place, complemented).
        /// </summary>
        static void Found(FolderRead r, int[] rows, Dictionary<string, int> twice, bool[] listed)
        {
            for (int n = 0; n < rows.Length; n++)
            {
                int k = twice != null ? twice[r.Entries[rows[n]].Name] : rows[n];
                if (listed[k]) rows[n] = ~rows[n];
                else
                {
                    listed[k] = true;
                    rows[n] = k;
                }
            }
        }

        // parts (one per read, With(FolderPicks)): what each read gives, newFrom the first row that joined just
        // now. Null comes back when that cannot be added from the reads alone, and nothing of this list has
        // changed then.
        RenameList ReadFolders(IList<FolderRead> reads, bool addFiles, Func<string, string> isProtected, int max,
            Func<string, string> protectDirectory, bool reuseArrays, IList<FolderPicks> parts = null, int newFrom = 0,
            CancellationToken ct = default, ImportProgress progress = null)
        {
            var folders = new List<RenameFolder>(Folders);
            var folderIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int f = 0; f < folders.Count; f++)
            {
                if ((f & 1023) == 0) ImportPoint(ct);
                folderIndex[folders[f].Path] = f;
            }
            // Which folder of the list each read is. One the list does not have yet becomes a new folder when its
            // files are added, and is left out (-1) when they are not.
            var place = new int[reads.Count];
            long incoming = 0;
            // (The folders that give entries of their own come first: their paths joined the list before any
            // folder's files did, and the folders are numbered in that order still.)
            for (int pass = parts == null ? 1 : 0; pass < 2; pass++)
                for (int k = 0; k < reads.Count; k++)
                {
                    if ((k & 1023) == 0) ImportPoint(ct);
                    var r = reads[k];
                    bool gives = parts != null && r.Entries != null && parts[k].Entries != null && parts[k].Entries.Length > 0;
                    if (parts != null && gives != (pass == 0)) continue;
                    if (r.PreviousPath != null && parts != null) return null;
                    if (!folderIndex.TryGetValue(r.PreviousPath ?? r.Path, out int f))
                    {
                        if (r.Entries == null || !(parts == null ? addFiles : gives || parts[k].AllFiles)) f = -1;
                        else
                        {
                            f = folders.Count;
                            folderIndex[r.Path] = f;
                            folders.Add(null);
                        }
                    }
                    place[k] = f;
                    if (r.Entries != null) incoming += r.Entries.Count;
                }
            // Only old folders read again can change their rows. Appending unrelated
            // folders needs no temporary copy of the previous preview.
            var first = new List<int>[Folders.Length];
            var known = Own;
            bool touches = false;
            foreach (int f in place)
                if ((uint)f < (uint)first.Length && first[f] == null)
                {
                    first[f] = new List<int>();
                    touches = true;
                }
            if (touches)
            {
                for (int i = 0; i < Count; i++)
                {
                    if ((i & 4095) == 0) ImportPoint(ct);
                    first[Folder[i]]?.Add(i);
                }
                if (!reuseArrays)
                    known = new Columns
                    {
                        Name = (string[])Name.Clone(), Size = (long[])Size.Clone(), Modified = (long[])Modified.Clone(),
                        Created = (long[])Created.Clone(), Changed = (long[])Changed.Clone(), FileId = (long[])FileId.Clone(),
                        Flags = (FileFlags[])Flags.Clone(), Before = Before.Copy(), Tags = Tags.Copy()
                    };
            }
            var destinations = folders.ToArray();
            // The files each read adds, by their place in what it read, in the order they join the list.
            var adds = addFiles ? new int[reads.Count][] : null;
            // The picked entries each read adds as rows of their own, in the order they join (~k: a row not found again).
            var ones = parts != null ? new int[reads.Count][] : null;
            bool odd = false;   // a path only System.IO.Path can cut: left to the long way
            int left = Math.Max(0, max - Count);   // how many more files the list may take
            // An import supplies one read per touched folder. A refresh can have duplicate paths after Undo:
            // keep those reads in order because they can update the same rows.
            // A tree whose files are added is the same once no folder comes twice and no limit can cut it short:
            // its folders are then worked out apart, on all cores.
            bool Apart()
            {
                var seen = new HashSet<int>();
                foreach (int f in place)
                    if (f >= 0 && !seen.Add(f)) return false;
                return true;
            }
            bool apart = parts != null && Apart();
            if (parts != null && !apart) return null;   // a folder handed over twice gives its rows by their paths
            bool together = reads.Count >= 4 && (reuseArrays ? Count >= 16000 && folderIndex.Count == Folders.Length :
                addFiles && incoming >= 16000 && incoming <= left && (apart || Apart()));
            FileFlags Marks(FolderEntry e, RenameFolder folder, bool checkNames) => RenameList.Marks(e, folder, checkNames, isProtected, protectDirectory);
            void VerifyFolder(int at, ref (int Capacity, Dictionary<string, int> Names) scratch)
            {
                var r = reads[at];
                int f = place[at];
                if (f < 0) return;
                var folder = new RenameFolder
                {
                    Path = r.Path, Why = r.Entries == null ? NotRead : r.Why, Filled = true,
                };
                if (f < Folders.Length) (folder.Scan, folder.Number) = (Folders[f].Scan, Folders[f].Number);
                var mine = f < first.Length && first[f].Count > 0 ? first[f] : null;
                // What a read gives: all its files, entries of its own - and a check of the rows that joined just
                // now by their paths and waited for it. A read with none of the three leaves its folder as it is:
                // by their paths, only the folders of new rows were checked.
                bool files = addFiles && (parts == null || parts[at].AllFiles);
                var picks = parts != null && r.Entries != null ? parts[at].Entries : null;
                bool awaited = parts == null || files || (mine != null && mine[mine.Count - 1] >= newFrom);
                if (!awaited && (picks == null || picks.Length == 0)) return;
                if (r.Entries == null)
                {
                    destinations[f] = folder;
                    // (one that is there and keeps its content to itself holds the items still)
                    if (mine != null && !System.IO.Directory.Exists(Organize.Organizer.Long(r.Path)))
                        for (int n = 0; n < mine.Count; n++)
                        {
                            if ((n & 4095) == 0) ImportPoint(ct);
                            known.Flags[mine[n]] |= FileFlags.Gone;
                        }
                    return;
                }
                ByName(r, ref scratch, ct);
                var byName = scratch.Names;
                bool twins = byName.Count != r.Entries.Count;
                if (twins) folder.Why = Twins;
                int[] rows = null;
                if (picks != null && picks.Length > 0)
                {
                    rows = Picked(r, picks, mine, known.Name, twins ? byName : null);
                    if (rows == null)
                    {
                        odd = true;
                        return;
                    }
                    if (rows.Length == 0 && !awaited) return;
                }
                destinations[f] = folder;
                var listed = new bool[r.Entries.Count];
                bool checkNames = CheckNames(r.Path, isProtected);
                if (mine != null)
                    for (int n = 0; n < mine.Count; n++)
                    {
                        if ((n & 255) == 0) ImportPoint(ct);
                        known.Settle(mine[n], r, folder, byName, listed, checkNames, isProtected, protectDirectory);
                    }
                if (rows != null)
                {
                    Found(r, rows, twins ? byName : null, listed);
                    ones[at] = rows;
                }
                if (files)
                {
                    // the folder's files join the list in File Explorer's order (IMG2 before IMG10): numbers follow the list
                    var inOrder = new int[r.Entries.Count];
                    int fresh = 0;
                    for (int k = 0; k < r.Entries.Count; k++)
                    {
                        if ((k & 4095) == 0) ImportPoint(ct);
                        if (!listed[k] && !r.Entries[k].IsFolder) inOrder[fresh++] = k;
                    }
                    Array.Resize(ref inOrder, fresh);
                    // (camera files - IMG_0001, IMG_0002 ... - come from the disk in that order already: one pass sees it)
                    var logical = Organize.Organizer.LogicalComparer.Instance;
                    bool sorted = true;
                    // A single pass takes fewer comparisons than sorting. It needs a
                    // larger folder to pay for starting workers on the first load.
                    if (fresh < 2 * ParallelSort.Min)
                    {
                        string previous = fresh == 0 ? null : r.Entries[inOrder[0]].Name;
                        for (int k = 1; k < fresh; k++)
                        {
                            if ((k & 4095) == 0) ImportPoint(ct);
                            string name = r.Entries[inOrder[k]].Name;
                            if (logical.Compare(previous, name) > 0) { sorted = false; break; }
                            previous = name;
                        }
                    }
                    else sorted = ParallelSort.Ordered(0, fresh, k => logical.Compare(r.Entries[inOrder[k - 1]].Name, r.Entries[inOrder[k]].Name) <= 0, ct);
                    if (!sorted)
                        ParallelSort.Sort(inOrder, (a, b) =>   // a folder of 100,000 on all cores
                        {
                            int c = logical.Compare(r.Entries[a].Name, r.Entries[b].Name);
                            return c != 0 ? c : a.CompareTo(b);
                        });
                    if (!together)
                    {
                        // a limit is met one folder after another
                        if (inOrder.Length > left) Array.Resize(ref inOrder, left);
                        left -= inOrder.Length;
                    }
                    adds[at] = inOrder;
                    if (inOrder.Length == listed.Length) return;   // no other names
                    foreach (int k in inOrder) listed[k] = true;
                }
                NameSet others = null;
                for (int k = 0; k < r.Entries.Count; k++)
                {
                    if ((k & 4095) == 0) ImportPoint(ct);
                    if (!listed[k])
                    {
                        others ??= new NameSet(listed.Length - (mine?.Count ?? 0) - (rows?.Length ?? 0) - (adds?[at]?.Length ?? 0));
                        others.Add(r.Entries[k].Name);
                    }
                }
                folder.Others = others ?? NameSet.None;
            }
            void Check(int k, ref (int Capacity, Dictionary<string, int> Names) scratch)
            {
                ImportPoint(ct);
                VerifyFolder(k, ref scratch);
                if (progress != null) Interlocked.Increment(ref progress.FoldersChecked);
            }
            if (together)
                Parallel.For<(int, Dictionary<string, int>)>(0, reads.Count, new ParallelOptions { CancellationToken = ct },
                    () => default, (k, loop, scratch) => { Check(k, ref scratch); return scratch; }, _ => { });
            else
            {
                (int, Dictionary<string, int>) scratch = default;
                for (int k = 0; k < reads.Count; k++) Check(k, ref scratch);
            }
            if (odd) return null;
            if (reuseArrays)
            {
                ImportPoint(ct);
                _orderedFilesFrom = int.MaxValue;   // the read may have corrected a name
                Folders = destinations;
                return this;
            }
            // The picked entries of every read come first, then the files of every read: as their paths joined
            // the list before any folder's files did.
            int picked = 0;
            var startOnes = ones != null ? new int[reads.Count] : null;
            if (ones != null)
                for (int k = 0; k < reads.Count; k++)
                {
                    startOnes[k] = Count + picked;
                    if (ones[k] != null) picked += ones[k].Length;
                }
            int added = 0;
            var start = new int[reads.Count];   // where each read's files begin in the new list
            for (int k = 0; k < reads.Count; k++)
            {
                start[k] = Count + picked + added;
                if (adds?[k] != null) added += adds[k].Length;
            }
            var list = Sized(Count + picked + added);
            list.Folders = destinations;
            if (apart && added > 0) list._orderedFilesFrom = Count + picked;
            CopyRowsTo(list, known, ct);
            void AddOnes(int at)
            {
                var from = reads[at].Entries;
                int into = place[at], row = startOnes[at];
                var here = destinations[into];
                bool checkNames = CheckNames(here.Path, isProtected);
                foreach (int k in ones[at])
                {
                    if ((row & 4095) == 0) ImportPoint(ct);
                    list.Folder[row] = into;
                    if (k < 0)
                    {
                        // as a row that joined by its path and was not found: its name, and nothing else known of it
                        list.Name[row] = from[~k].Name;
                        list.Flags[row++] = FileFlags.TypeFromDisk | FileFlags.Gone;
                        continue;
                    }
                    var e = from[k];
                    list.Name[row] = e.Name;
                    list.Size[row] = e.Size;
                    list.Modified[row] = e.Modified;
                    list.Created[row] = e.Created;
                    list.Changed[row] = e.IsLink ? 0 : e.Changed;
                    list.FileId[row] = e.FileId;
                    list.Flags[row++] = Marks(e, here, checkNames);
                }
            }
            void AddFiles(int at)
            {
                ImportPoint(ct);
                if (ones?[at] != null && ones[at].Length > 0) AddOnes(at);
                if (adds[at] == null || adds[at].Length == 0) return;
                var entries = reads[at].Entries;
                int f = place[at], i = start[at];
                var folder = destinations[f];
                bool checkNames = CheckNames(folder.Path, isProtected);
                foreach (int k in adds[at])
                {
                    if ((i & 4095) == 0) ImportPoint(ct);
                    var e = entries[k];
                    list.Name[i] = e.Name;
                    list.Folder[i] = f;
                    list.Size[i] = e.Size;
                    list.Modified[i] = e.Modified;
                    list.Created[i] = e.Created;
                    list.Changed[i] = e.IsLink ? 0 : e.Changed;
                    list.FileId[i] = e.FileId;
                    list.Flags[i] = Marks(e, folder, checkNames);
                    i++;
                }
            }
            if (adds != null)
            {
                if (together) Parallel.For(0, reads.Count, new ParallelOptions { CancellationToken = ct }, AddFiles);
                else for (int k = 0; k < reads.Count; k++) AddFiles(k);
            }
            return list;
        }

        /// <summary>This list in another order: <paramref name="order"/> names the files, first to last (numbers follow it).</summary>
        public RenameList InOrder(int[] order)
        {
            var list = Sized(order.Length);
            list.Folders = Folders;
            void CopyRows(int from, int to)
            {
                for (int k = from; k < to; k++) CopyTo(order[k], list, k);
            }
            if (order.Length < 100000) CopyRows(0, order.Length);
            else Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, order.Length, 8192),
                range => CopyRows(range.Item1, range.Item2));
            return list;
        }

#if TESTS
        /// <summary>
        /// This list without some of its files (taken off the list, not off the disk).  Their names stay taken in
        /// their folders; folders left without a file go too.
        /// </summary>
        public RenameList Without(ICollection<int> files) => Without(files, CancellationToken.None);
#endif

        internal RenameList RestoreWith(RenameList newer, Func<string, string> protect, Func<string, string> protectDirectory, CancellationToken ct)
        {
            if (newer.Count == 0) return this;
            // Plus skips names already in this list. Read their folders too, so a file picked again keeps its current details.
            var paths = new string[newer.Count];
            var touched = new HashSet<int>();
            for (int i = 0; i < paths.Length; i++)
            {
                if ((i & 4095) == 0) ImportPoint(ct);
                paths[i] = newer.PathOf(i);
                touched.Add(newer.Folder[i]);
            }
            var list = Plus(paths, int.MaxValue, out _, true, ct);
            var reads = Read(touched.Select(f => newer.Folders[f].Path).ToArray(), protect, ct);
            return list.ReadFolders(reads, false, protect, int.MaxValue, protectDirectory, reuseArrays: list != this, ct: ct);
        }

        internal RenameList Without(ICollection<int> files, CancellationToken ct)
        {
            ImportPoint(ct);
            if (files.Count == 0) return this;
            var gone = new bool[Count];
            var byFolder = _byFolder == null ? null : (int[])_byFolder.Clone();
            // A negative count reserves the names leaving each folder. Folders
            // that disappear altogether need no copy of their name set.
            var map = new int[Folders.Length];
            int marked = 0, examined = 0;
            foreach (int i in files)
            {
                if ((examined++ & 4095) == 0) ImportPoint(ct);
                if (gone[i]) continue;
                gone[i] = true;
                marked++;
                if (byFolder != null) byFolder[AddedWith?[i] ?? 0]--;
                if ((Flags[i] & FileFlags.Gone) == 0) map[Folder[i]]--;
            }
            // Usually only a few rows leave. Move the runs between them together,
            // without storing another index for every row that stays.
            var list = Sized(Count - marked);
            list._byFolder = byFolder;
            int at = 0;
            for (int i = 0; i < Count;)
            {
                if ((i & 4095) == 0) ImportPoint(ct);
                if (gone[i]) { i++; continue; }
                int start = i++;
                while (i < Count && !gone[i])
                {
                    if ((i & 4095) == 0) ImportPoint(ct);
                    i++;
                }
                if (i - start < 32)
                    for (int k = start; k < i; k++) CopyTo(k, list, at++);
                else
                {
                    CopyRowsTo(list, Own, ct, start, at, i - start);
                    at += i - start;
                }
            }
            // Folders that still have files, numbered as they first appear.
            var folders = new List<RenameFolder>();
            for (int k = 0; k < list.Count; k++)
            {
                if ((k & 4095) == 0) ImportPoint(ct);
                int f = list.Folder[k];
                if (map[f] <= 0)
                {
                    var old = Folders[f];
                    if (map[f] < 0) old = old.With(old.Path, old.Others.Count == 0 ? new NameSet(-map[f]) : old.Others.Copy());
                    folders.Add(old);
                    map[f] = folders.Count;
                }
                list.Folder[k] = map[f] - 1;
            }
            list.Folders = folders.ToArray();
            foreach (int i in files)
            {
                if ((examined++ & 4095) == 0) ImportPoint(ct);
                if (!gone[i] || (Flags[i] & FileFlags.Gone) != 0) continue;
                gone[i] = false;
                int f = map[Folder[i]];
                if (f > 0) list.Folders[f - 1].Others.Add(Name[i]);
            }
            ImportPoint(ct);
            return list;
        }

        /// <summary>This list after a run: the files it renamed under their new names, each remembering the one before.</summary>
        public RenameList Renamed(RenamePlan done)
        {
            var list = Sized(Count);
            list.Folders = Folders;
            var rows = Own;
            rows.Before = null;   // only this run's successful changes have an earlier name
            CopyRowsTo(list, rows, CancellationToken.None);
            for (int i = 0; i < Count; i++)
            {
                if (done.State[i] != FileState.Renamed) continue;
                list.Before[i] = Name[i];
                list.Name[i] = done.NewName[i];
            }
            if (done.DirectoriesReady > 0) RebaseFolders(done, list);
            list.FollowNames(this);
            return list;
        }
    }
}
