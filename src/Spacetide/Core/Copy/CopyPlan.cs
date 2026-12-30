using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    /// <summary>What happens to a file whose name is taken where it goes.</summary>
    internal enum CopyClash { Skip, Replace, ReplaceOlder, KeepBoth, Review }

    /// <summary>
    /// Everything one run copies, read from the drive before anything is written: the folders (a folder always after
    /// the one it is in) and their files, in arrays - a run of a million files makes no object per file.  The folders
    /// are listed on several threads, each into arrays of its own (<see cref="Part"/>); a folder's files lie together
    /// in one of them, in the order the drive listed them.  Where a folder is already at the destination, that one is
    /// listed too, so the plan knows which names are taken before it asks anyone to confirm.
    /// </summary>
    internal sealed unsafe partial class CopyPlan
    {
        // ---- what a file's flags say ----
        /// <summary>Stored in a way of its own (a link, encrypted, compressed, sparse, in the cloud, with extended
        /// attributes): Windows' own copy carries it, and the copy is compared afterwards.</summary>
        internal const byte Special = 1;
        /// <summary>Its name was taken at the destination when the plan was made.</summary>
        internal const byte There = 2;
        /// <summary>Left where it is, as the choice for taken names says.</summary>
        internal const byte Leave = 4;
        /// <summary>Goes under another name (<see cref="NewNames"/>): two of the picked items share a name.</summary>
        internal const byte Renamed = 8;
        /// <summary>Keep the existing file and add a numbered copy, even if the overall policy changes.</summary>
        internal const byte KeepPair = 16;
        // A name surrogate points elsewhere. A normal CopyFileEx would materialize its target.
        internal const byte FileLink = 32;
        /// <summary>What is there is the copy an earlier run made of it (<see cref="Earlier.Copies"/>): it gives way, and nobody
        /// is asked.</summary>
        internal const byte Mine = 64;

        // ---- what became of a file ----
        internal const byte Pending = 0, Copied = 1, Skipped = 2, Failed = 3, Moved = 4;

        /// <summary>What the files hold that a finished run could not copy or move.</summary>
        internal long FailedBytes()
        {
            long bytes = 0;
            foreach (var part in Parts)
                for (int i = 0; i < part.Count; i++) if (part.Result[i] == Failed) bytes += part.Size[i];
            return bytes;
        }

        /// <summary>The files one listing thread found.</summary>
        internal sealed class Part
        {
            internal char[] Names;
            internal int NameChars, Count;
            internal int[] NameAt;
            internal ushort[] NameLength;
            internal long[] Size, Created, Modified;
            internal uint[] Attributes;
            internal byte[] Flags, Result;

            internal Part(int capacity = 256, int nameChars = 0)
            {
                Names = new char[nameChars == 0 ? capacity * 64 : nameChars];
                NameAt = new int[capacity];
                NameLength = new ushort[capacity];
                Size = new long[capacity]; Created = new long[capacity]; Modified = new long[capacity];
                Attributes = new uint[capacity];
                Flags = new byte[capacity]; Result = new byte[capacity];
            }

            internal int Add(char* name, int chars, long size, long created, long modified, uint attributes, byte flags)
            {
                if (Count == Size.Length)
                {
                    int n = Count * 2;
                    Array.Resize(ref NameAt, n); Array.Resize(ref NameLength, n); Array.Resize(ref Size, n);
                    Array.Resize(ref Created, n); Array.Resize(ref Modified, n); Array.Resize(ref Attributes, n);
                    Array.Resize(ref Flags, n); Array.Resize(ref Result, n);
                }
                if (NameChars + chars > Names.Length) Array.Resize(ref Names, Math.Max(Names.Length * 2, NameChars + chars));
                fixed (char* to = &Names[NameChars]) Buffer.MemoryCopy(name, to, chars * 2, chars * 2);
                int i = Count++;
                NameAt[i] = NameChars;
                NameLength[i] = (ushort)chars;
                NameChars += chars;
                Size[i] = size; Created[i] = created; Modified[i] = modified; Attributes[i] = attributes; Flags[i] = flags;
                return i;
            }

            internal string Name(int i) => new string(Names, NameAt[i], NameLength[i]);

            // A name, length and timestamp can all survive another transfer replacing
            // a file. Keep both identities, only for files that need confirmation.
            // One listing thread appends in file order. Fixed pages avoid copying
            // all the earlier snapshots as a large review grows.
            const int Page = 32;
            internal readonly struct Review
            {
                internal readonly int File;
                internal CopyRun.Approval Source { get; }
                internal CopyRun.Approval Target { get; }

                internal Review(int file, CopyRun.Approval source, CopyRun.Approval target)
                {
                    File = file;
                    Source = source;
                    Target = target;
                }
            }

            Review[][] _review;
            internal int Reviews { get; private set; }

            internal void Remember(CopyRun.Approval source, CopyRun.Approval target)
            {
                int page = Reviews / Page, slot = Reviews % Page;
                _review ??= new Review[1][];
                if (page == _review.Length) Array.Resize(ref _review, page * 2);
                ref var records = ref _review[page];
                if (records == null) records = new Review[page < 2 ? 2 : Page];
                else if (slot == records.Length) Array.Resize(ref records, slot * 2);
                records[slot] = new Review(Count, source, target);
                Reviews++;
            }

            internal ref readonly Review ReviewAt(int at) => ref _review[at / Page][at % Page];

            internal int ReviewIndex(int file)
            {
                // When replacing a whole folder the first probe usually hits.
                // With gaps, search only the records that could match this file.
                int low = 0, high = Math.Min(file, Reviews - 1);
                for (int at = high; low <= high; at = low + (high - low) / 2)
                {
                    int current = ReviewAt(at).File;
                    if (current == file) return at;
                    if (current < file) low = at + 1;
                    else high = at - 1;
                }
                return -1;
            }

            internal bool TryReview(int file, out Review record)
            {
                int at = ReviewIndex(file);
                record = at >= 0 ? ReviewAt(at) : default;
                return at >= 0;
            }
        }

        // ---- folders ----
        internal int Folders, Roots;    // the selected folders and loose groups occupy [0, Roots)
        internal string[] From = new string[64], To = new string[64], Problem = new string[64];
        internal int[] Parent = new int[64], Root = new int[64], PartOf = new int[64], First = new int[64], Count = new int[64];
        internal long[] FolderCreated = new long[64], FolderModified = new long[64];
        internal (ulong, ulong, ulong)?[] SourceFolderIds, ListedTargetIds;
        internal (ulong, ulong, ulong)? TargetId;
        /// <summary>The destination as it was listed, or null where nothing had to be.</summary>
        internal (ulong, ulong, ulong)? TargetSeen => Folders == 1 && (FolderFlags[0] & FolderLoose) != 0 && string.Equals(To[0], Target, StringComparison.OrdinalIgnoreCase)
            ? ListedTargetIds?[0] : TargetId;
        internal uint[] FolderAttributes = new uint[64];
        /// <summary>1: the folder was at the destination when planned.  2: it holds only the files picked from it, and
        /// those go straight into the destination (the folder itself is not copied).  4: a move within one drive -
        /// what is in it changes folders, and no data is copied.  8: such a folder with no folder of its name where it
        /// goes: it is moved whole, in one step, and what is in it is not even listed.  16: something in it was not taken
        /// into the plan, or it stayed although it was to be moved.</summary>
        internal byte[] FolderFlags = new byte[64];
        internal const byte FolderThere = 1, FolderLoose = 2, FolderSame = 4, FolderWhole = 8, FolderShort = 16;

        internal Part[] Parts;
        /// <summary>The names of files that go under another name, by part and index.</summary>
        internal Dictionary<long, string> NewNames;
        /// <summary>The names files got during the run, where theirs was taken by then; the same way.</summary>
        internal Dictionary<long, string> Numbered;

        // ---- totals ----
        internal long Files, Bytes;                 // to be written, or moved file by file
        // Track the longest two transfers while counting. No second scan or per-file scheduling data.
        internal (long Size, int Folder, int Index) Largest, NextLargest;
        internal long LargeFiles, LargeBytes;       // copies eligible for the large-file pipeline
        internal const int TinyLimit = 512;
        internal long TinyFiles;                    // nonempty files below the usual NTFS resident threshold
        internal long Room;                         // what the copies take on the drive they go to
        internal long WholeFolders;                 // folders moved in one step each
        internal long Kept, KeptBytes;              // left as the choice for taken names says
        internal long Replaced, ReplacedBytes;      // files at the destination this run replaces, and what they hold
        internal long Again, AgainBytes;            // of those, copies an earlier run made of the same files
        internal long LinksLeft;                    // links to other folders, which are not followed
        internal readonly List<string> Unread = new List<string>();   // folders and picked items that could not be read
        internal int UnreadCount;
        internal string Target;
        internal readonly IgnoredPaths Rules = IgnoredPaths.Current;
        internal CopyClash Clash;
        internal bool Move;
        /// <summary>What an earlier run of the same items did: this one takes only the rest, and puts each item where that one did.</summary>
        internal sealed partial class Earlier
        {
            /// <summary>Where a picked folder went, and the name a picked file got where that is not its own.</summary>
            internal readonly Dictionary<string, string> To = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            /// <summary>The names of the files done, by their folder; null for every file in it.</summary>
            internal readonly Dictionary<string, HashSet<string>> Done = new Dictionary<string, HashSet<string>>(ByPath.One);
            /// <summary>The files a move copied without removing the original, or whose copy is not like it, and the names of those
            /// copies: they go again, over that copy.</summary>
            internal readonly Dictionary<string, string> Copies = new Dictionary<string, string>(ByPath.One);
            /// <summary>The picked folders a move took away with all that was in them.</summary>
            internal readonly HashSet<string> Whole = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            /// <summary>The picked files that stay where they are although they are among those done: skipped, or taken off.</summary>
            internal readonly HashSet<string> Stays = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            /// <summary>How many files are not done; those left as the choice for taken names says are not among them.</summary>
            internal long Files;
            /// <summary>Of those, how many were skipped one by one in the run that had the rights.</summary>
            internal long ByHand;
        }

        Earlier _earlier;
        HashSet<string> _before;   // the picked items that are not in the plan because that run did them
        internal bool[] Gone;      // by folder, those a move took away, once it runs

        /// <summary>What this run did, for one that takes the rest.</summary>
        /// <param name="off">A file of an item that was taken off the run, by folder, part and place: nobody waits for it.</param>
        /// <param name="settled">Files skipped and taken off count as done: the other run does not ask about them again.</param>
        /// <param name="skips">But those skipped one by one here do not.</param>
        internal Earlier Rest(Func<int, int, int, bool> off, bool settled = false, CopyItems skips = null)
        {
            var rest = new Earlier();
            if (_earlier != null)
            {
                foreach (var went in _earlier.To) rest.To[went.Key] = went.Value;
                foreach (var done in _earlier.Done) rest.Done[done.Key] = done.Value;
                foreach (var copy in _earlier.Copies) rest.Copies[copy.Key] = copy.Value;
                rest.Whole.UnionWith(_earlier.Whole);
                rest.Stays.UnionWith(_earlier.Stays);
            }
            for (int d = 0; d < Folders; d++)
            {
                bool loose = (FolderFlags[d] & FolderLoose) != 0;
                if (Parent[d] < 0 && !loose)
                {
                    rest.To[From[d]] = To[d];
                    if (Gone?[d] == true) rest.Whole.Add(From[d]);
                }
                if (Count[d] == 0) continue;
                var part = Parts[PartOf[d]];
                var names = Names(loose);
                List<string> undone = null;
                for (int i = First[d], end = i + Count[d]; i < end; i++)
                {
                    byte result = part.Result[i];
                    bool again = result == Copied && (Move || Damaged(PartOf[d], i)), done = result == Moved || result == Copied && !again;
                    bool byHand = result == Skipped && (part.Flags[i] & Leave) == 0 && skips?.Skipped(PartOf[d], i) == true;
                    if (done || !byHand && settled && (result == Skipped || off(d, PartOf[d], i)))
                    {
                        names.Add(part.Name(i));
                        if (loose && !done) rest.Stays.Add(PathOf(d, part, i));
                    }
                    else
                    {
                        if (loose) (undone ??= new List<string>()).Add(part.Name(i));
                        if (byHand) { if (!loose) { rest.Files++; rest.ByHand++; } }
                        else if ((part.Flags[i] & Leave) == 0 && result != Skipped && !off(d, PartOf[d], i)) rest.Files++;
                    }
                    if (again) rest.Copies[CopyKey(PathOf(d, part, i), loose)] = NameThere(PartOf[d], i) ?? part.Name(i);
                }
                if (undone != null) names.ExceptWith(undone);   // (of two names alike in all but their case one may be done)
                if (names.Count == 0) continue;
                bool all = names.Count == Count[d] && !loose;
                string key = DoneKey(From[d], To[d], loose);
                if (!all && rest.Done.TryGetValue(key, out var before) && before != null) names.UnionWith(before);
                rest.Done[key] = all ? null : names;
            }
            if (NewNames != null)
                for (int d = 0; d < Folders; d++)
                    if ((FolderFlags[d] & FolderLoose) != 0)
                        for (int i = First[d], end = i + Count[d]; i < end; i++)
                            if (NewNames.TryGetValue(Key(PartOf[d], i), out string name))
                            {   // (a sorted file keeps the folder it has of its own)
                                string path = PathOf(d, Parts[PartOf[d]], i);
                                rest.To[path] = rest.FolderOf(path) != null ? Join(To[d], name) : name;
                            }
            return rest;
        }

        // Cross-drive immediate moves verify zero-shell protection synchronously at plan time
        // and run the full SHGetKnownFolderPath check during transfer, before any removal.
        internal List<(string Path, bool Folder)> DeferredSafety;

        /// <summary>The name a file got where that is not its own, or null.</summary>
        internal string NameThere(int part, int index)
        {
            long key = Key(part, index);
            return Numbered != null && Numbered.TryGetValue(key, out string name) || NewNames != null && NewNames.TryGetValue(key, out name) ? name : null;
        }

        const char Own = '|';   // (in no path: before the folder a file has of its own)

        // (a folder and files picked from it can both be in one run, and each has files done of its own)
        static string DoneKey(string from, string to, bool loose) => loose ? from + Own + to : from;
        static string CopyKey(string path, bool loose) => loose ? path + Own : path;
        static HashSet<string> Names(bool loose) => new HashSet<string>(loose ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        // What is in a picked folder is named as Windows lists it, and a folder can hold two names that differ by case alone.
        // Files picked one by one may be written in any case.
        sealed class ByPath : IEqualityComparer<string>
        {
            internal static readonly ByPath One = new ByPath();
            public bool Equals(string a, string b) => string.Equals(a, b, a.IndexOf(Own) < 0 ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
            public int GetHashCode(string path) => StringComparer.OrdinalIgnoreCase.GetHashCode(path);
        }

        internal static long Key(int part, int index) => ((long)part << 32) | (uint)index;

        int _waiting;   // workers waiting for a folder, under the plan lock

        void AddFolder(string from, string to, int parent, long created, long modified, uint attributes, byte flags)
        {
            lock (this)
            {
                if (Folders == From.Length)
                {
                    int n = Folders * 2;
                    Array.Resize(ref From, n); Array.Resize(ref To, n); Array.Resize(ref Problem, n); Array.Resize(ref Parent, n);
                    Array.Resize(ref Root, n); Array.Resize(ref PartOf, n); Array.Resize(ref First, n); Array.Resize(ref Count, n);
                    Array.Resize(ref FolderCreated, n); Array.Resize(ref FolderModified, n);
                    if (SourceFolderIds != null) Array.Resize(ref SourceFolderIds, n);
                    if (ListedTargetIds != null) Array.Resize(ref ListedTargetIds, n);
                    Array.Resize(ref FolderAttributes, n); Array.Resize(ref FolderFlags, n);
                }
                int d = Folders++;
                From[d] = from; To[d] = to; Parent[d] = parent; Root[d] = parent < 0 ? d : Root[parent];
                FolderCreated[d] = created; FolderModified[d] = modified;
                FolderAttributes[d] = attributes; FolderFlags[d] = flags;
                if (_waiting != 0) Monitor.Pulse(this);
            }
        }

        void Missed(string path, string why)
        {
            lock (Unread)
            {
                UnreadCount++;
                if (Unread.Count < 50) Unread.Add(path + "\n" + why);
            }
        }

#if TESTS
        /// <summary>A move is done as one to another drive is - copied, read back, then removed - on one drive.</summary>
        internal static bool OtherDriveForTests;
#endif

        // why nothing is copied or moved: each names the folder or file on the line after it
        internal const string IntoItself = "The destination is inside this folder. Choose another destination:",
            FolderOnItself = "This folder is already in the destination folder. Choose another one:",
            FileOnItself = "This file is already in the destination folder. Choose another one:";

        /// <summary>
        /// Reads what the picked files and folders hold and what is in their way at <paramref name="target"/>.
        /// Throws <see cref="IOException"/> with words for the user when the run cannot be done at all.
        /// </summary>
        internal static CopyPlan Make(IList<string> sources, string target, CopyClash clash, int threads, CancellationToken ct,
            Action<long, long> progress = null, bool move = false, bool reportIgnoredPicks = false, bool deferShellSafety = false,
            bool duplicateInPlace = false, Earlier earlier = null) =>
            StuckCalls.Guard(ct, calls => Make(sources, target, clash, threads, ct, progress, move, reportIgnoredPicks, deferShellSafety,
                duplicateInPlace, calls, earlier));

        static CopyPlan Make(IList<string> sources, string target, CopyClash clash, int threads, CancellationToken ct,
            Action<long, long> progress, bool move, bool reportIgnoredPicks, bool deferShellSafety, bool duplicateInPlace, StuckCalls calls,
            Earlier earlier)
        {
            // GetFullPath alone resolves "\folder" or "D:folder" against the working directory.
            target = IgnoredPaths.Normalize(target) ?? throw new IOException("Choose a whole folder path for the destination.");
            if (Wsl.ReadOnly(target)) throw new IOException(Wsl.ReadOnlyNote);
            if (ServerFolder.Is(target)) throw new IOException(ServerFolder.FileManagerOnly);
            var plan = new CopyPlan { Target = target, Clash = clash, Move = move };
            plan._earlier = earlier;
            var ignored = plan.Rules;
            if (ignored.Hides(target)) throw new IOException(IgnoredPaths.Reason);
            string targetDrive = move ? VolumeInfo.GetVolumeRoot(target) : null;
            Dictionary<string, string> parentRoots = null;
            string SourceVolume(string path, bool link)
            {
                if (!link)
                {
                    string parent = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        parent = Trim(parent);
                        if (parentRoots != null && parentRoots.TryGetValue(parent, out string known)) return known;
                        if (VolumeInfo.OnLetterVolume(parent))
                        {
                            string root = parent.Substring(0, 3);
                            (parentRoots ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))[parent] = root;
                            return root;
                        }
                    }
                }
                return VolumeInfo.GetVolumeRoot(path);
            }
            bool SameDrive(string path, bool link = false) =>
#if TESTS
                !OtherDriveForTests &&
#endif
                move && string.Equals(SourceVolume(path, link), targetDrive, StringComparison.OrdinalIgnoreCase);
            var looseBy = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var taken = new Dictionary<string, Suffix>(StringComparer.OrdinalIgnoreCase);
            var looseNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // a picked file -> its new name
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<(string Path, bool Folder, bool VerifiedLocal)> deferSafety = null;
            void CheckDeferred()
            {
                if (deferSafety == null) return;
                foreach (var item in deferSafety)
                {
                    string why = WhyNotMoved(item.Path, item.Folder);
                    if (why != null) throw new IOException("This item cannot be moved. " + why + "\n" + item.Path);
                }
            }
            // A single directory read also classifies ordinary file moves. Keep every
            // protection check, even when ReadPicked has already checked each full path.
            int nameChars = 0;
            (ulong, ulong, ulong)? pickedFolder = null;
            bool canDuplicate = !move && (duplicateInPlace || clash == CopyClash.KeepBoth);
            var batch = sources.Count < 8 || sources.Count > 65536 || earlier != null ? null
                : ReadPicked(sources, canDuplicate ? null : target, ignored, ct, looseBy, out nameChars, out pickedFolder);
            for (int k = 0; (move || batch == null) && k < sources.Count; k++)
            {
                ct.ThrowIfCancellationRequested();
                string path = batch != null ? sources[k] : Full(sources[k]);
                if (batch == null && !Scanning.WslSessions.CanRead(path))
                    throw new IOException(string.Format(Scanning.ScanUnavailableException.NotThere, path));
                if (batch == null && !seen.Add(path)) continue;
                if (batch == null && ignored.Hides(path))
                {
                    // A file manager can hand us an explicitly selected item the desktop
                    // queue would have filtered out. Report it without opening it.
                    if (reportIgnoredPicks) plan.Missed(path, IgnoredPaths.Reason);
                    continue;
                }
                // One query also gives us the dates for a picked folder. Keep the
                // framework fallback for sharing conflicts and its usual error reports.
                string full = null;
                bool found = false;
                EntryInfo info = default;
                FileAttributes attributes;
                if (batch != null) attributes = (FileAttributes)batch[k].Attributes;
                else
                {
                    full = Organize.Organizer.Long(path);
                    found = GetFileAttributesExW(full, 0, out info);
                    try { attributes = found ? info.Attributes : File.GetAttributes(full); }
                    catch (Exception ex) when (move && earlier != null && (ex is FileNotFoundException || ex is DirectoryNotFoundException) &&
                        earlier.Took(path, target)) { (plan._before ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(path); continue; }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { plan.Missed(path, ex.Message); continue; }
                }
                bool link = (attributes & FileAttributes.ReparsePoint) != 0;
                bool isDir = (attributes & FileAttributes.Directory) != 0;
                if (move)
                {
                    // a move takes the original away: never from where Windows or a program needs it.
                    // If Safety is still initializing in the background, check zero-shell rules now
                    // and overlap the full Known Folder check with read-only directory listing.
                    if (SafetyFast.Ready)
                    {
                        string why = WhyNotMoved(path, isDir);
                        if (why != null) throw new IOException("This item cannot be moved. " + why + "\n" + path);
                    }
                    else
                    {
                        string fast = SafetyFast.QuickMoveBlock(path, isDir);
                        if (fast != null) throw new IOException("This item cannot be moved. " + fast + "\n" + path);
                        bool verifiedLocal = false;
                        if (!link)
                        {
                            string parent = Path.GetDirectoryName(path);
                            if (!string.IsNullOrEmpty(parent))
                            {
                                string pTrim = Trim(parent);
                                if (pTrim.Length > 3)
                                {
                                    if (parentRoots != null && parentRoots.ContainsKey(pTrim)) verifiedLocal = true;
                                    else if (VolumeInfo.OnLetterVolume(pTrim))
                                    {
                                        (parentRoots ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))[pTrim] = pTrim.Substring(0, 3);
                                        verifiedLocal = true;
                                    }
                                }
                                else verifiedLocal = VolumeInfo.OnLetterVolume(path);
                            }
                        }
                        (deferSafety ??= new List<(string, bool, bool)>(sources.Count)).Add((path, isDir, verifiedLocal));
                    }
                }
                if (batch != null) continue;
                if (isDir && !link)
                {
                    if (PathScope.IsUnder(target, path))
                    {
                        CheckDeferred();
                        throw new IOException(IntoItself + "\n" + path);
                    }
                    string name = path.Length <= 3 ? path.Substring(0, 1) : Path.GetFileName(path);
                    string to = Join(target, Free(name, taken));
                    // A folder copied into the folder it is in gets a copy beside it under a numbered name, as a file does.
                    if (canDuplicate && string.Equals(to, path, StringComparison.OrdinalIgnoreCase))
                        to = Join(target, CopyName(target, name, true, taken));
                    if (earlier != null && earlier.To.TryGetValue(path, out string went)) to = went;
                    if (ignored.Hides(to)) { plan.Missed(path, IgnoredPaths.Reason); continue; }
                    if (string.Equals(to, path, StringComparison.OrdinalIgnoreCase))
                    {
                        CheckDeferred();
                        throw new IOException(FolderOnItself + "\n" + path);
                    }
                    if (!found)
                    {
                        var folder = new DirectoryInfo(full);
                        info.Created = folder.CreationTimeUtc.ToFileTimeUtc();
                        info.Modified = folder.LastWriteTimeUtc.ToFileTimeUtc();
                    }
                    plan.AddFolder(path, to, -1, info.Created, info.Modified,
                        (uint)attributes, SameDrive(path, link: false) ? FolderSame : (byte)0);
                }
                else
                {
                    // a link to a folder is copied as Windows copies it, as one item: it goes with the files
                    string folder = Path.GetDirectoryName(path);
                    if (folder == null) { plan.Missed(path, "This item has no parent folder."); continue; }
                    string own = earlier?.FolderOf(path);
                    bool here = string.Equals(Trim(folder), own ?? target, StringComparison.OrdinalIgnoreCase);
                    if (here && (!canDuplicate || isDir))
                    {
                        CheckDeferred();
                        throw new IOException(FileOnItself + "\n" + path);
                    }
                    if (own != null) folder += Own + own;
                    if (!looseBy.TryGetValue(folder, out var list)) looseBy[folder] = list = new List<string>();
                    string name = Path.GetFileName(path), free = here || own != null ? name : Free(name, taken);
                    if (earlier != null && (earlier.Copies.TryGetValue(CopyKey(path, true), out string named) || earlier.To.TryGetValue(path, out named))) free = Path.GetFileName(named);
                    if (free != name) looseNames[path] = free;
                    list.Add(name);
                }
            }
            // (the files of each such folder, by its number less the first of them)
            var loose = new List<List<string>>(looseBy.Count);
            int firstLoose = plan.Folders;
            foreach (var group in looseBy)
            {
                int own = group.Key.IndexOf(Own);
                string dir = Trim(own < 0 ? group.Key : group.Key.Substring(0, own)), into = own < 0 ? target : group.Key.Substring(own + 1);
                bool same =
#if TESTS
                    !OtherDriveForTests &&
#endif
                    move && string.Equals(parentRoots != null && parentRoots.TryGetValue(dir, out string known)
                        ? known : VolumeInfo.GetVolumeRoot(dir), own < 0 ? targetDrive : VolumeInfo.GetVolumeRoot(into), StringComparison.OrdinalIgnoreCase);
                loose.Add(group.Value);
                plan.AddFolder(dir, into, -1, 0, 0, 0, (byte)(FolderLoose | (same ? FolderSame : 0)));
            }

            // listing: start only as many workers as needed so loose files and flat folders avoid spawning idle OS threads
            // and multi-megabyte buffers; grow lazily up to maxWorkers when subdirectories are discovered.
            plan.Roots = plan.Folders;
            bool allLoose = plan.Roots > 0, allCrossDrive = true;
            bool sameDriveFolders = move && looseBy.Count == 0;
            for (int r = 0; r < plan.Roots; r++)
            {
                if ((plan.FolderFlags[r] & FolderLoose) == 0) allLoose = false;
                if ((plan.FolderFlags[r] & FolderSame) != 0) allCrossDrive = false;
                else sameDriveFolders = false;
            }
            bool deferToRun = false;
            if (deferShellSafety && allCrossDrive && deferSafety != null && !SafetyFast.Ready)
            {
                deferToRun = SafetyFast.PreCheckSafeToDefer(deferSafety, out string fastBlock);
                if (fastBlock != null) throw new IOException(fastBlock);
                if (deferToRun)
                {
                    var items = new List<(string, bool)>(deferSafety.Count);
                    foreach (var item in deferSafety) items.Add((item.Path, item.Folder));
                    plan.DeferredSafety = items;
                }
            }
            int maxWorkers = Math.Max(1, Math.Min(threads, 64));
            if (allLoose) maxWorkers = Math.Max(1, Math.Min(maxWorkers, plan.Roots));
            bool checkNow = deferSafety != null && !deferToRun;
            using var listStop = checkNow ? CancellationTokenSource.CreateLinkedTokenSource(ct) : null;
            var listToken = listStop?.Token ?? ct;
            System.Threading.Tasks.Task<string> safetyTask = !checkNow ? null : System.Threading.Tasks.Task.Run(() =>
            {
                foreach (var item in deferSafety)
                {
                    string why = WhyNotMoved(item.Path, item.Folder);
                    if (why != null)
                    {
                        listStop.Cancel();
                        return "This item cannot be moved. " + why + "\n" + item.Path;
                    }
                }
                return (string)null;
            });

            try
            {
                // Files picked in separate folders all land directly under the one destination.
                // Index it once for this plan, then let the listing threads read that snapshot.
                // Copying still resolves collisions again on the actual destination handles.
                if (!allLoose && looseBy.Count <= 1 && OpenFolder(target, out var destination) == 0)
                {
                    try { plan.TargetId = CopyRun.WindowsCopyId(destination); }
                    finally { Close(ref destination); }
                }
                var pickedTarget = looseBy.Count > 1 ? NamesThere(target, listToken, out plan.TargetId,
                    allLoose && earlier == null && taken.Count <= IndexLimit ? taken.Keys : null) : null;
                // A file from another folder must not replace a selected original, in either pick order.
                var originals = looseBy.Count > 1 && looseBy.TryGetValue(target, out var local)
                    ? new HashSet<string>(local, StringComparer.OrdinalIgnoreCase) : null;
                // Loose selections have a known size. Start near the average per worker and
                // grow as usual for long names or an uneven distribution between workers.
                int capacity = allLoose ? Math.Min(256, 1 + (sources.Count - 1) / maxWorkers) : 256;
                var parts = new Part[maxWorkers];
                long files = 0, bytes = 0;
                Exception failure = null;

                if (maxWorkers == 1)
                {
                    if (batch != null) parts[0] = new Part(batch.Length, nameChars);
                    else if (allLoose) parts[0] = new Part(capacity);
                    byte* buffer = null;
                    try
                    {
                        for (int d = 0; d < plan.Folders; d++)
                        {
                            listToken.ThrowIfCancellationRequested();
                            List<string> names = (plan.FolderFlags[d] & FolderLoose) != 0 ? loose[d - firstLoose] : null;
                            plan.List(d, 0, parts, ref buffer, names, looseNames, pickedTarget, originals, ref files, ref bytes, listToken, batch, pickedFolder);
                            progress?.Invoke(files, bytes);
                        }
                    }
                    finally { FreeBuffer(buffer); }
                }
                else if (allLoose)
                {
                    // These groups cannot add child folders. Use the existing pool and hand out
                    // source folders by index without locking the plan to claim each one.
                    int next = -1;
                    CopyRun.ForEach(maxWorkers, maxWorkers, me =>
                    {
                        using var working = calls.Enter();
                        byte* buffer = null;
                        try
                        {
                            parts[me] = new Part(capacity);
                            for (int d; (d = Interlocked.Increment(ref next)) < plan.Folders;)
                            {
                                listToken.ThrowIfCancellationRequested();
                                if (Volatile.Read(ref failure) != null) break;
                                plan.List(d, me, parts, ref buffer, loose[d - firstLoose], looseNames, pickedTarget, originals, ref files, ref bytes, listToken);
                                progress?.Invoke(Interlocked.Read(ref files), Interlocked.Read(ref bytes));
                            }
                        }
                        catch (Exception ex) { Interlocked.CompareExchange(ref failure, ex, null); }
                        finally { FreeBuffer(buffer); }
                    });
                }
                else
                {
                    // Roots and then children are appended to the plan in listing order.
                    // Claim each index once under the same lock that publishes the folder.
                    int next = 0, busy = 0, started = 0;
                    var tasksRun = new List<System.Threading.Tasks.Task>(Math.Min(maxWorkers, 16));
                    Action<int> runWorker = null;
                    void MaybeGrow()
                    {
                        if (started >= maxWorkers || failure != null) return;
                        // A whole folder needs only a few lookups. Widen more slowly
                        // on the same drive until a merge turns up individual files.
                        int waiting = plan.Folders - next, pending = waiting + busy;
                        int want = Math.Min(maxWorkers, sameDriveFolders && files == 0 ? (pending + 15) / 16 : (pending + 3) / 4);
                        while (started < want && waiting > started - busy)
                        {
                            int me = started++;
                            tasksRun.Add(System.Threading.Tasks.Task.Run(() => runWorker(me)));
                        }
                    }
                    runWorker = me =>
                    {
                        using var working = calls.Enter();
                        byte* buffer = null;
                        try
                        {
                            for (;;)
                            {
                                int d;
                                lock (plan)
                                {
                                    MaybeGrow();
                                    while (next == plan.Folders && busy > 0 && failure == null)
                                    {
                                        plan._waiting++;
                                        try { Monitor.Wait(plan); }
                                        finally { plan._waiting--; }
                                    }
                                    if (next == plan.Folders || failure != null) return;
                                    d = next++;
                                    busy++;
                                }
                                try
                                {
                                    listToken.ThrowIfCancellationRequested();
                                    List<string> names = null;
                                    if ((plan.FolderFlags[d] & FolderLoose) != 0) names = loose[d - firstLoose];
                                    plan.List(d, me, parts, ref buffer, names, looseNames, pickedTarget, originals, ref files, ref bytes, listToken);
                                    progress?.Invoke(Interlocked.Read(ref files), Interlocked.Read(ref bytes));
                                }
                                catch (Exception ex) { lock (plan) failure ??= ex; }
                                finally
                                {
                                    lock (plan)
                                    {
                                        busy--;
                                        // A child wakes one worker when added. Wake the rest only at the end.
                                        if (plan._waiting != 0 && (failure != null || busy == 0 && next == plan.Folders))
                                            Monitor.PulseAll(plan);
                                    }
                                }
                            }
                        }
                        finally { FreeBuffer(buffer); }
                    };
                    // Run worker 0 on the calling thread so a single flat folder spawns zero extra workers.
                    started = 1;
                    runWorker(0);
                    foreach (var t in tasksRun) t.GetAwaiter().GetResult();
                    if (started < maxWorkers) Array.Resize(ref parts, started);
                }
                if (safetyTask != null)
                {
                    string blocked = safetyTask.GetAwaiter().GetResult();
                    if (blocked != null) throw new IOException(blocked);
                    ct.ThrowIfCancellationRequested();
                }
                if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                // A replacement cannot be taken back, so it never comes before the full check: a move that
                // replaces files has that check now, before anything is copied.
                if (plan.DeferredSafety != null && plan.Replaced != 0)
                {
                    string blocked = CheckDeferredSafety(plan.DeferredSafety);
                    if (blocked != null) throw new IOException(blocked);
                    plan.DeferredSafety = null;
                }
                // A worker that moved only whole folders has no files to store.
                for (int i = 0; i < parts.Length; i++) parts[i] ??= new Part(0);
                plan.Parts = parts;
                plan.Total();
                return plan;
            }
            catch (OperationCanceledException) when (safetyTask != null)
            {
                string blocked = safetyTask.GetAwaiter().GetResult();
                if (blocked != null) throw new IOException(blocked);
                ct.ThrowIfCancellationRequested();
                throw;
            }
            finally
            {
                if (safetyTask != null && !safetyTask.IsCompleted) safetyTask.GetAwaiter().GetResult();
            }
        }

        internal static string CheckDeferredSafety(List<(string Path, bool Folder)> items)
        {
            foreach (var item in items)
            {
                string why = WhyNotMoved(item.Path, item.Folder);
                if (why != null) return "This item cannot be moved. " + why + "\n" + item.Path;
            }
            return null;
        }

        static string WhyNotMoved(string path, bool folder)
        {
            if (IgnoredPaths.Current.Block(path, folder) is string ignored) return ignored;
            string why = Safety.CannotOrganize(path);
            if (why != null) return "It is " + why + ".";
            return Safety.WhyKept(path, folder) == null ? null
                : "Windows or a program needs it" + (folder ? ", or something inside it," : "") + " in its current place.";
        }

        static readonly char[] InvalidLeaf = Path.GetInvalidFileNameChars();

        struct Picked
        {
            internal long Size, Created, Modified;
            internal uint Attributes, Tag;
        }

        // Explorer commonly supplies many files from one folder. One bounded directory
        // scan can classify them and collect the same information used by List. Nothing
        // enters the plan unless every selected file has one exact, ordinary name.
        static Picked[] ReadPicked(IList<string> sources, string excludedFolder, IgnoredPaths rules, CancellationToken ct,
            Dictionary<string, List<string>> looseBy, out int nameChars, out (ulong, ulong, ulong)? folderId)
        {
            nameChars = 0;
            folderId = null;
            int count = sources.Count;
            string folder = Path.GetDirectoryName(sources[0]);
            if (!Scanning.WslSessions.CanRead(folder)) return null;
            if (string.IsNullOrEmpty(folder) || string.Equals(Trim(folder), excludedFolder, StringComparison.OrdinalIgnoreCase)) return null;
            string prefix = folder.EndsWith("\\", StringComparison.Ordinal) ? folder : folder + "\\";
            var names = new List<string>(count);
            // With the names in strict order either way, they are unique.
            // Only build the index if the selection or the listing breaks that order.
            bool reverse = false;
            Dictionary<string, int> slots = null;
            void IndexNames()
            {
                slots = new Dictionary<string, int>(count, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < names.Count; i++) slots.Add(names[i], i);
            }
            for (int i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                string path = sources[i];
                if (!path.StartsWith(prefix, StringComparison.Ordinal) || path.Length <= prefix.Length ||
                    path.IndexOf('\\', prefix.Length) >= 0 || path != Path.GetFullPath(path) || rules.Hides(path)) return null;
                string name = path.Substring(prefix.Length);
                if (name.Length > 255 || name.IndexOfAny(InvalidLeaf) >= 0) return null;
                if (slots == null && i > 0)
                {
                    int order = StringComparer.OrdinalIgnoreCase.Compare(names[i - 1], name);
                    if (i == 1) reverse = order > 0;
                    if (order == 0 || (order > 0) != reverse) IndexNames();
                }
                if (slots != null)
                {
                    slots[name] = i;
                    if (slots.Count != i + 1) return null;
                }
                nameChars += name.Length;
                names.Add(name);
            }
            if (OpenFolder(folder, out IntPtr handle) != 0) return null;
            byte* buffer = null;
            try
            {
                EnsureBuffer(ref buffer);
                var info = new Picked[count];
                bool invalid = false;
                int remaining = count;
                void Match(char* p, int n, long size, long created, long modified, uint attributes, uint tag)
                {
                    if (invalid) return;
                    int index = reverse ? remaining - 1 : count - remaining;
                    if (slots != null || remaining == 0 || !ExactName(p, n, names[index]))
                    {
                        if (slots == null) IndexNames();
                        string name = new string(p, 0, n);
                        if (!slots.TryGetValue(name, out index)) return;
                        if (names[index] != name) { invalid = true; return; }
                    }
                    if (info[index].Attributes != 0 || attributes == 0 ||
                        (attributes & (Native.FILE_ATTRIBUTE_DIRECTORY | Native.FILE_ATTRIBUTE_REPARSE_POINT)) != 0)
                    { invalid = true; return; }
                    info[index] = new Picked { Size = size, Created = created, Modified = modified, Attributes = attributes, Tag = tag };
                    remaining--;
                }
                Entry match = Match;
                Each(handle, folder, buffer, null, match, ct, budget: count * 512);
                if (invalid) return null;
                if (remaining != 0)
                {
                    // A small selection in a large directory. Ask the index for
                    // only the missing names on a separate search handle.
                    if (OpenFolder(folder, out var search) != 0) return null;
                    try
                    {
                        for (int i = 0; i < count; i++)
                        {
                            if (info[i].Attributes != 0) continue;
                            One(search, folder, buffer, names[i], match, ct);
                            if (invalid || info[i].Attributes == 0) return null;
                        }
                    }
                    finally { Native.NtClose(search); }
                }
                folderId = CopyRun.WindowsCopyId(handle);
                looseBy.Add(folder, names);
                return info;
            }
            catch (IOException) { return null; }
            finally
            {
                FreeBuffer(buffer);
                Native.NtClose(handle);
            }
        }

        const int IndexLimit = 32;
        const int ListBuffer = 256 * 1024;

        // Whole folders on the same volume need no listing. Allocate at most
        // one buffer per worker, on its first directory read.
        static void EnsureBuffer(ref byte* buffer)
        {
            if (buffer == null) buffer = (byte*)System.Runtime.InteropServices.Marshal.AllocHGlobal(ListBuffer);
        }

        static void FreeBuffer(byte* buffer)
        {
            if (buffer != null) System.Runtime.InteropServices.Marshal.FreeHGlobal((IntPtr)buffer);
        }

        /// <summary>The folders in which <paramref name="result"/> added, replaced or took away something: a merge can write into
        /// folders several levels below the destination.  By the plan's own folders, renamed ones too, without a look at the drives.</summary>
        internal HashSet<string> ChangedFolders(CopyResult result)
        {
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int d = 0; d < Folders; d++)
            {
                int parent = Parent[d];
                bool gone = Move && result.GoneFolders[d];
                bool made = result.NewFolders[d] || gone && (FolderFlags[d] & FolderWhole) != 0;
                // One new or removed branch is covered by the first existing parent.
                if (made && (parent < 0 || !result.NewFolders[parent])) changed.Add(To[d]);
                if (gone && (parent < 0 || !result.GoneFolders[parent])) changed.Add(From[d]);
                if (Count[d] == 0 || made && (!Move || gone)) continue;
                var part = Parts[PartOf[d]];
                for (int i = First[d], end = i + Count[d]; i < end; i++)
                {
                    byte state = part.Result[i];
                    if (state == Pending || state == Skipped) continue;
                    if (!made) changed.Add(To[d]);
                    if (!Move || gone) break;
                    if (state != Moved) continue;
                    changed.Add(From[d]);
                    break;
                }
            }
            return changed;
        }

        /// <summary>The names under which something came to be directly in the destination.</summary>
        internal List<string> Landed(CopyResult result)
        {
            var names = new List<string>();
            for (int d = 0; d < Roots; d++)
            {
                if ((FolderFlags[d] & FolderLoose) == 0) { names.Add(FileTree.NameIn(To[d])); continue; }
                var part = Parts[PartOf[d]];
                for (int i = First[d], end = i + Count[d]; i < end; i++)
                    if (part.Result[i] is not (Pending or Skipped)) names.Add(NewNames != null && NewNames.TryGetValue(Key(PartOf[d], i), out string name) ? FileTree.NameIn(name) : part.Name(i));
            }
            return names;
        }

        /// <summary>The picked items that are folders.</summary>
        internal HashSet<string> PickedFolders()
        {
            var picked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int d = 0; d < Roots; d++)
                if ((FolderFlags[d] & FolderLoose) == 0) picked.Add(From[d]);
            return picked;
        }

        static string Trim(string path) => path.Length > 3 ? path.TrimEnd('\\') : path;

        /// <summary>The whole path of a picked item. Windows' own call drops a dot or a space at the end of a name and takes
        /// "nul" for a device. Such names come from Linux or another system, and without that end it is the name of
        /// another file, which would be copied or moved in its place.</summary>
        internal static string Full(string picked)
        {
            string path = Trim(picked), full = Trim(Path.GetFullPath(picked));
            if (full == path) return full;
            if (full.StartsWith(@"\\.\", StringComparison.Ordinal)) return path.StartsWith(@"\\.\", StringComparison.Ordinal) ? full : path;
            return IsOddWhole(path) ? path : full;
        }

        // A whole path with a name in it that ends in a dot or a space, or is nothing else: "..." would be the folder it is in.
        static bool IsOddWhole(string path)
        {
            int at = path.StartsWith(@"\\", StringComparison.Ordinal) ? 2 : path.Length > 3 && path[1] == ':' && path[2] == '\\' ? 3 : -1;
            if (at < 0 || path.IndexOf('/') >= 0) return false;
            bool odd = false;
            foreach (string name in path.Substring(at).Split('\\'))
            {
                if (name.Length == 0 || name == "." || name == "..") return false;
                odd |= name[name.Length - 1] is '.' or ' ';
            }
            return odd;
        }

        // A reserved name needs a counter only when it occurs again. Reservations never
        // leave this plan, so numbers already tried for this name cannot become free.
        sealed class Suffix { internal int Last = 1; }

        /// <summary>
        /// The name a copy gets beside its original, in the folder that holds both: "name (2)", "name (3)" and so on,
        /// the first one free there and not given to another item of the same run. A file keeps its extension at the
        /// end, as the copier numbers it (CopyRun.Numbered); a folder is numbered after its whole name.
        /// </summary>
        internal static string CopyName(string folder, string name, bool isFolder) => CopyName(folder, name, isFolder, null);

        static string CopyName(string folder, string name, bool isFolder, Dictionary<string, Suffix> taken)
        {
            string stem = name, ext = "";
            if (!isFolder) Organize.Organizer.Split(name, out stem, out ext);
            for (int n = 2; ; n++)
            {
                string next = WithNumber(stem, n, ext), path = Join(folder, next);
                if (taken != null && taken.ContainsKey(next) || Organize.Organizer.There(Organize.Organizer.Long(path))) continue;
                taken?.Add(next, null);
                return next;
            }
        }

        /// <summary>"name (2).txt"; a name as long as Windows takes gives up its last letters for the number.</summary>
        internal static string WithNumber(string stem, int n, string ext)
        {
            string number = " (" + n + ")";
            int room = 255 - number.Length - ext.Length;
            if (stem.Length > room && room > 1) stem = stem.Substring(0, char.IsHighSurrogate(stem[room - 1]) ? room - 1 : room);
            return stem + number + ext;
        }

        /// <summary>
        /// The picked items that are not in <paramref name="target"/> already. A cut pasted into the folder it is in
        /// changes nothing, as in File Explorer: such an item stays where it is.
        /// </summary>
        internal static string[] Elsewhere(string[] sources, string target)
        {
            target = IgnoredPaths.Normalize(target);
            if (target == null || sources == null) return sources;
            List<string> rest = null;
            for (int i = 0; i < sources.Length; i++)
            {
                string folder;
                try { folder = Path.GetDirectoryName(Full(sources[i])); }
                catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { folder = null; }
                bool here = !string.IsNullOrEmpty(folder) && string.Equals(Trim(folder), target, StringComparison.OrdinalIgnoreCase);
                if (here && rest == null)
                {
                    rest = new List<string>(sources.Length);
                    for (int k = 0; k < i; k++) rest.Add(sources[k]);
                }
                else if (!here) rest?.Add(sources[i]);
            }
            return rest == null ? sources : rest.ToArray();
        }

        static string Free(string name, Dictionary<string, Suffix> taken)
        {
            if (!taken.TryGetValue(name, out Suffix suffix))
            {
                taken.Add(name, null);
                return name;
            }
            if (suffix == null) taken[name] = suffix = new Suffix();
            Organize.Organizer.Split(name, out string stem, out string ext);
            string next;
            // Someone may have picked an explicitly numbered file in the meantime.
            do { next = stem + " (" + ++suffix.Last + ")" + ext; } while (taken.ContainsKey(next));
            taken.Add(next, null);
            return next;
        }

        /// <summary>The files in a folder, by name; null when it cannot be opened.</summary>
        internal static ICollection<string> FileNames(string folder) => NamesThere(folder, CancellationToken.None, out _)?.Keys;

        static Dictionary<string, (long Modified, long Size)> NamesThere(string path, CancellationToken ct,
            out (ulong, ulong, ulong)? id, ICollection<string> selected = null)
        {
            byte* buffer = null;
            try { return NamesThere(path, ref buffer, ct, out id, selected); }
            finally { FreeBuffer(buffer); }
        }

        static Dictionary<string, (long Modified, long Size)> NamesThere(string path, ref byte* buffer, CancellationToken ct,
            out (ulong, ulong, ulong)? id, ICollection<string> selected)
        {
            id = null;
            if (OpenFolder(path, out IntPtr target) != 0) return null;
            try
            {
                id = CopyRun.WindowsCopyId(target);
                EnsureBuffer(ref buffer);
                var names = new Dictionary<string, (long, long)>(StringComparer.OrdinalIgnoreCase);
                void Record(char* name, int chars, long size, long created, long modified, uint attributes, uint tag)
                {
                    if ((attributes & Native.FILE_ATTRIBUTE_DIRECTORY) == 0) names[new string(name, 0, chars)] = (modified, size);
                }
                // Avoid a second pass on small directories. Only use individual lookups
                // when the first response alone would need hundreds of temporary strings.
                if (Each(target, path, buffer, null, Record, ct, selected != null) == Listing.Crowded &&
                    !TrySelectedNames(target, path, buffer, selected, Record, ct))
                {
                    names.Clear();
                    Each(target, path, buffer, null, Record, ct);
                }
                return names;
            }
            finally { Native.NtClose(target); }
        }

        void RememberFolder(int d, IntPtr folder, (ulong, ulong, ulong)? expected = null)
        {
            var id = CopyRun.WindowsCopyId(folder);
            if (expected.HasValue && id != expected) throw new IOException(Message(FolderChanged) + "\n" + From[d]);
            lock (this)
            {
                SourceFolderIds ??= new (ulong, ulong, ulong)?[From.Length];
                SourceFolderIds[d] = id;
            }
        }

        /// <summary>Lists one folder: its files into the worker's arrays, its folders at the end of the plan.
        /// A folder already at the destination is listed first, for the names that are taken.</summary>
        void List(int d, int partIndex, Part[] parts, ref byte* buffer, List<string> only, Dictionary<string, string> newNames,
            Dictionary<string, (long Modified, long Size)> pickedTarget, HashSet<string> originals,
            ref long files, ref long bytes, CancellationToken ct,
            Picked[] batch = null, (ulong, ulong, ulong)? pickedFolder = null)
        {
            string from, to;
            bool loose, same, parentThere;
            lock (this)
            {
                from = From[d]; to = To[d];
                int parent = Parent[d];
                parentThere = parent < 0 || (FolderFlags[parent] & FolderThere) != 0;
                loose = (FolderFlags[d] & FolderLoose) != 0; same = (FolderFlags[d] & FolderSame) != 0;
            }
            bool duplicate = loose && string.Equals(from, to, StringComparison.OrdinalIgnoreCase);
            bool own = loose && !string.Equals(to, Target, StringComparison.OrdinalIgnoreCase);   // (a folder of its own: see Earlier.FolderOf)
            if (own) (pickedTarget, originals) = (null, null);
            var there = loose ? pickedTarget : null;
            var destination = loose && !own ? TargetId : null;
            if (parentThere && there == null) there = NamesThere(to, ref buffer, ct, out destination,
                only != null && only.Count <= IndexLimit && newNames.Count == 0 ? only : null);
            if (there != null)
            {
                lock (this)
                {
                    FolderFlags[d] |= FolderThere;
                    ListedTargetIds ??= new (ulong, ulong, ulong)?[To.Length];
                    ListedTargetIds[d] = destination;
                }
            }
            else if (same && !loose && !Rules.Below(to) && !Rules.Below(from))
            {
                // nothing of its name is where it goes: the whole folder changes places in one step
                if (OpenFolder(from, out var folder) == 0)
                {
                    try { RememberFolder(d, folder); }
                    finally { Native.NtClose(folder); }
                }
                lock (this) { FolderFlags[d] |= FolderWhole; PartOf[d] = partIndex; First[d] = parts[partIndex]?.Count ?? 0; Count[d] = 0; }
                Interlocked.Increment(ref WholeFolders);
                return;
            }

            var part = parts[partIndex] ??= new Part();
            var rules = Rules;
            bool checkFrom = rules.Below(from), checkTo = rules.Below(to);
            HashSet<string> done = null;
            bool allDone = _earlier != null && _earlier.Done.TryGetValue(DoneKey(from, to, loose), out done) && done == null;
            var copies = _earlier?.Copies.Count > 0 ? _earlier.Copies : null;
            int first = part.Count;
            long foundFiles = 0, foundBytes = 0;
            int status = OpenFolder(from, out IntPtr source, noFollow: !loose);
            if (status != 0)
            {
                lock (this) Problem[d] = Message(status);
                Missed(from, Message(status));
            }
            else
            {
                try
                {
                    // A parent's directory index can still hold stale timestamps after a child changed.
                    // Use the folder handle already open for the listing. Loose files have no folder to stamp.
                    if (!loose)
                    {
                        if (!Query(source, out var folderInfo) ||
                            (folderInfo.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && Redirects(source))
                            throw new IOException(Message(FolderChanged) + "\n" + from);
                        lock (this) { FolderCreated[d] = folderInfo.Created; FolderModified[d] = folderInfo.Modified; }
                    }
                    RememberFolder(d, source, pickedFolder);

                    string pickedName = null;
                    void Take(char* name, int chars, long size, long created, long modified, uint attributes, uint tag)
                    {
                        // Ordinary new files stay in the listing buffer. Share any
                        // name or path the exclusions and replacement checks need.
                        string leaf = pickedName, full = null;
                        string Leaf() => leaf ??= new string(name, 0, chars);
                        string SourcePath() => full ??= Join(from, Leaf());

                        if (checkFrom || checkTo)
                        {
                            string path = SourcePath();
                            if (checkFrom && rules.Hides(path)) return;
                            if (checkTo && rules.Hides(Join(to, loose && newNames.TryGetValue(path, out string given) ? given : Leaf())))
                            {
                                Missed(path, IgnoredPaths.Reason);
                                if (!loose) lock (this) FolderFlags[d] |= FolderShort;
                                return;
                            }
                        }
                        bool link = (attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 &&
                                    (tag & Native.IO_REPARSE_TAG_NAME_SURROGATE_BIT) != 0;
                        if ((attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0)
                        {
                            if (loose) { Missed(SourcePath(), "A link to a folder is not copied."); return; }
                            if (link) { Interlocked.Increment(ref LinksLeft); return; }   // leads elsewhere: not followed
                            string child = Leaf();
                            AddFolder(Join(from, child), Join(to, child), d, created, modified, attributes, same ? FolderSame : (byte)0);
                            return;
                        }
                        if (allDone || done != null && done.Contains(Leaf()))
                        {
                            if (loose) lock (this) (_before ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(SourcePath());
                            return;
                        }
                        const uint ownWay = Native.FILE_ATTRIBUTE_REPARSE_POINT | Native.FILE_ATTRIBUTE_ENCRYPTED |
                            Native.FILE_ATTRIBUTE_COMPRESSED | Native.FILE_ATTRIBUTE_SPARSE_FILE | Native.FILE_ATTRIBUTE_OFFLINE |
                            Native.FILE_ATTRIBUTE_RECALL_ON_OPEN | Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS;
                        // (tag: the size of a file's extended attributes where it is no link)
                        byte flags = (attributes & ownWay) != 0 || tag != 0 ? Special : (byte)0;
                        if (link) flags |= FileLink;
                        string renamed = null;
                        if (loose && newNames.Count > 0) newNames.TryGetValue(SourcePath(), out renamed);
                        string copy = null;
                        if (copies != null && copies.TryGetValue(CopyKey(SourcePath(), loose), out copy) && copy != Leaf()) renamed = copy;
                        if (renamed != null) flags |= Renamed;
                        // Keep these out of replacement review. The writer claims a free name on the actual folder.
                        if (duplicate || loose && originals != null && originals.Contains(renamed ?? Leaf()))
                            flags |= KeepPair;
                        else if (there != null && there.Count != 0 && there.TryGetValue(renamed ?? Leaf(), out var taken))
                        {
                            flags |= There;
                            // (FAT keeps the time in steps of two seconds)
                            bool mine = copy != null && taken.Size == size && Math.Abs(taken.Modified - modified) <= 2 * TimeSpan.TicksPerSecond;
                            bool leave = !mine && (Clash == CopyClash.Skip || Clash == CopyClash.ReplaceOlder && taken.Modified >= modified);
                            if (leave) flags |= Leave;
                            else if (mine || Clash != CopyClash.KeepBoth)
                            {
                                Interlocked.Increment(ref Replaced);
                                Interlocked.Add(ref ReplacedBytes, taken.Size);
                                if (mine)
                                {
                                    flags |= Mine;
                                    Interlocked.Increment(ref Again);
                                    Interlocked.Add(ref AgainBytes, taken.Size);
                                }
                                var incoming = CopyRun.Snapshot(SourcePath(), modified, size);
                                var existing = CopyRun.Snapshot(Join(to, renamed ?? Leaf()), taken.Modified, taken.Size);
                                part.Remember(incoming, existing);
                            }
                        }
                        int i = part.Add(name, chars, size, created, modified, attributes, flags);
                        if (renamed != null)
                            lock (this) (NewNames ??= new Dictionary<long, string>())[Key(partIndex, i)] = renamed;
                        foundFiles++;
                        foundBytes += size;
                    }
                    if (batch != null)
                    {
                        for (int i = 0; i < batch.Length; i++)
                        {
                            ct.ThrowIfCancellationRequested();
                            ref var item = ref batch[i];
                            pickedName = only[i];
                            fixed (char* p = pickedName) Take(p, pickedName.Length, item.Size, item.Created, item.Modified, item.Attributes, item.Tag);
                        }
                    }
                    else
                    {
                        EnsureBuffer(ref buffer);
                        Entry take = Take;
                        if (only == null) Each(source, from, buffer, null, take, ct);
                        else
                            foreach (string name in only)
                                if (One(source, from, buffer, name, take, ct) == Listing.Empty) Missed(Join(from, name), Organize.OrganizeRun.NoItem);
                    }
                }
                finally { Native.NtClose(source); }
            }
            lock (this) { PartOf[d] = partIndex; First[d] = first; Count[d] = part.Count - first; }
            Interlocked.Add(ref files, foundFiles);
            Interlocked.Add(ref bytes, foundBytes);
        }

        delegate void Entry(char* name, int chars, long size, long created, long modified, uint attributes, uint tag);

        // Ask the directory index only about the final names. Do not open any files.
        // Fall back to listing for remote, case-sensitive or unsupported folders.
        static bool TrySelectedNames(IntPtr folder, string path, byte* buffer, ICollection<string> selected, Entry entry, CancellationToken ct)
        {
            const int FileCaseSensitiveInformation = 71;
            uint flags = 0;
            if (Native.NtQueryInformationFile(folder, out _, &flags, sizeof(uint), FileCaseSensitiveInformation) != 0 || flags != 0)
                return false;
            foreach (string name in selected)
            {
                // A directory handle can retain its first search pattern. Start each
                // lookup on a new handle relative to the folder we already hold.
                ct.ThrowIfCancellationRequested();
                if (Create(folder, "", FILE_LIST_DIRECTORY | SYNCHRONIZE, Native.FILE_SHARE_ALL, FILE_OPEN,
                    FILE_DIRECTORY_FILE | FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_FOR_BACKUP_INTENT, 0, 0, out var search) != 0)
                    return false;
                try { Each(search, path, buffer, name, entry, ct); }
                catch (IOException) { return false; }
                finally { Native.NtClose(search); }
            }
            return true;
        }

        // A provider may retain the first search mask on a directory handle.
        // Accept a reused lookup only for the exact requested name. A fresh
        // lookup also handles short names and differences in case.
        static Listing One(IntPtr folder, string path, byte* buffer, string name, Entry entry, CancellationToken ct)
        {
            if (Each(folder, path, buffer, name, entry, ct, exact: true) == Listing.Listed)
                return Listing.Listed;
            int status = Create(folder, "", FILE_LIST_DIRECTORY | SYNCHRONIZE, Native.FILE_SHARE_ALL, FILE_OPEN,
                FILE_DIRECTORY_FILE | FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_FOR_BACKUP_INTENT, 0, 0, out var search);
            if (status != 0) throw new IOException(Message(status) + "\n" + path);
            try { return Each(search, path, buffer, name, entry, ct); }
            finally { Native.NtClose(search); }
        }

        enum Listing { Empty, Listed, Crowded }

        static bool ExactName(char* name, int chars, string expected)
        {
            if (chars != expected.Length) return false;
            for (int i = 0; i < chars; i++)
                if (name[i] != expected[i]) return false;
            return true;
        }

        static Listing Each(IntPtr folder, string path, byte* buffer, string only, Entry entry, CancellationToken ct, bool probe = false, int budget = 0, bool exact = false)
        {
            if (only != null && only.Length > Native.MaxNameChars) throw new PathTooLongException();
            var result = Listing.Empty;
            bool first = true;
            fixed (char* pattern = only)
            {
                var text = new Native.UNICODE_STRING
                {
                    Length = (ushort)((only?.Length ?? 0) * 2), MaximumLength = (ushort)((only?.Length ?? 0) * 2), Buffer = (IntPtr)pattern
                };
                for (;;)
                {
                    ct.ThrowIfCancellationRequested();
                    uint length = budget == 0 ? ListBuffer : (uint)Math.Min(ListBuffer, budget);
                    int status = Native.NtQueryDirectoryFile(folder, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io, buffer, length,
                        Native.FileFullDirectoryInformation, 0, only == null ? IntPtr.Zero : (IntPtr)(&text), (byte)(first ? 1 : 0));
                    first = false;
                    if (status == Native.STATUS_NO_MORE_FILES || status == Native.STATUS_NO_SUCH_FILE) return result;
                    if (status != 0) throw new IOException("This folder could not be listed: " + Message(status) + "\n" + path);
                    if ((long)io.Information == 0) return result;
                    if (probe && (long)io.Information >= 52 * 1024 && path.Length >= 3 && path[1] == ':' &&
                        Native.GetDriveTypeW(path.Substring(0, 3)) == 3) return Listing.Crowded;
                    probe = false;
                    for (byte* e = buffer; ;)
                    {
                        uint next = *(uint*)e;
                        int chars = *(int*)(e + 60) / 2;
                        char* name = (char*)(e + 68);
                        if (exact && (next != 0 || !ExactName(name, chars, only))) return Listing.Empty;
                        if (!(chars == 1 && name[0] == '.') && !(chars == 2 && name[0] == '.' && name[1] == '.'))
                        {
                            result = Listing.Listed;
                            entry(name, chars, *(long*)(e + 40), *(long*)(e + 8), *(long*)(e + 24), *(uint*)(e + 56), *(uint*)(e + 64));
                        }
                        if (next == 0) break;
                        e += next;
                    }
                    if (only != null) return result;
                    if (budget != 0 && (budget -= (int)io.Information) < 1024) return result;
                }
            }
        }

        /// <summary>Sums up what will be written and what is left, once the listing is done.</summary>
        void Total()
        {
            Files = Bytes = LargeFiles = LargeBytes = TinyFiles = Kept = KeptBytes = Room = 0;
            Largest = NextLargest = default;
            for (int d = 0; d < Folders; d++)
            {
                var part = Parts[PartOf[d]];
                bool same = (FolderFlags[d] & FolderSame) != 0;
                for (int i = First[d], end = First[d] + Count[d]; i < end; i++)
                {
                    if ((part.Flags[i] & Leave) != 0) { Kept++; KeptBytes += part.Size[i]; continue; }
                    Files++;
                    Bytes += part.Size[i];
                    if (part.Size[i] > 0 && part.Size[i] < TinyLimit) TinyFiles++;
                    if (!same && part.Size[i] >= CopyRun.LargeFrom && (part.Flags[i] & Special) == 0)
                    {
                        LargeFiles++;
                        long size = part.Size[i];
                        LargeBytes += size;
                        if (size > Largest.Size)
                        {
                            NextLargest = Largest;
                            Largest = (size, d, i);
                        }
                        else if (size > NextLargest.Size) NextLargest = (size, d, i);
                    }
                    if (!same) Room += (part.Size[i] + 4095) & ~4095L;      // (a file takes whole clusters)
                }
            }
        }

        internal string PathOf(int folder, Part part, int i) => Join(From[folder], part.Name(i));

        /// <summary>A name in a folder ("C:\" already ends in its \).</summary>
        internal static string Join(string folder, string name) =>
            folder.Length > 0 && folder[folder.Length - 1] == '\\' ? folder + name : folder + "\\" + name;
    }
}
