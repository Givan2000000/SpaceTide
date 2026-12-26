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
    internal sealed unsafe class CopyPlan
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
        }

        // ---- folders ----
        internal int Folders;
        internal string[] From = new string[64], To = new string[64], Problem = new string[64];
        internal int[] Parent = new int[64], Root = new int[64], PartOf = new int[64], First = new int[64], Count = new int[64];
        internal long[] FolderCreated = new long[64], FolderModified = new long[64];
        internal (ulong, ulong, ulong)?[] SourceFolderIds, ListedTargetIds;
        internal (ulong, ulong, ulong)? TargetId;
        internal uint[] FolderAttributes = new uint[64];
        /// <summary>1: the folder was at the destination when planned.  2: it holds only the files picked from it, and
        /// those go straight into the destination (the folder itself is not copied).  4: a move within one drive -
        /// what is in it changes folders, and no data is copied.  8: such a folder with no folder of its name where it
        /// goes: it is moved whole, in one step, and what is in it is not even listed.</summary>
        internal byte[] FolderFlags = new byte[64];
        internal const byte FolderThere = 1, FolderLoose = 2, FolderSame = 4, FolderWhole = 8;

        internal Part[] Parts;
        /// <summary>The names of files that go under another name, by part and index.</summary>
        internal Dictionary<long, string> NewNames;
        // Only replacements need per-file identities. A name, length and timestamp
        // can all survive another transfer replacing the file during confirmation.
        internal Dictionary<long, (CopyRun.Approval Source, CopyRun.Approval Target)> ReviewTargets;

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
        internal long LinksLeft;                    // links to other folders, which are not followed
        internal readonly List<string> Unread = new List<string>();   // folders and picked items that could not be read
        internal int UnreadCount;
        internal string Target;
        internal readonly IgnoredPaths Rules = IgnoredPaths.Current;
        internal CopyClash Clash;
        internal bool Move;
#if !NATIVE_PASTE
        /// <summary>What an earlier run of the same items did: this one takes only the rest, and puts each item where that one did.</summary>
        internal sealed class Earlier
        {
            /// <summary>Where a picked folder went, and the name a picked file got where that is not its own.</summary>
            internal readonly Dictionary<string, string> To = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            /// <summary>The names of the files done, by their folder; null for every file in it.</summary>
            internal readonly Dictionary<string, HashSet<string>> Done = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            /// <summary>How many files are not done; those left as the choice for taken names says are not among them.</summary>
            internal long Files;
        }

        Earlier _earlier;

        /// <summary>What this run did, for one that takes the rest.</summary>
        /// <param name="off">A file of an item that was taken off the run, by folder, part and place: nobody waits for it.</param>
        internal Earlier Rest(Func<int, int, int, bool> off)
        {
            var rest = new Earlier();
            if (_earlier != null)
            {
                foreach (var went in _earlier.To) rest.To[went.Key] = went.Value;
                foreach (var done in _earlier.Done) rest.Done[done.Key] = done.Value;
            }
            for (int d = 0; d < Folders; d++)
            {
                bool loose = (FolderFlags[d] & FolderLoose) != 0;
                if (Parent[d] < 0 && !loose) rest.To[From[d]] = To[d];
                if (Count[d] == 0) continue;
                var part = Parts[PartOf[d]];
                var names = new HashSet<string>(StringComparer.Ordinal);
                for (int i = First[d], end = i + Count[d]; i < end; i++)
                {
                    byte result = part.Result[i];
                    // (a move that copied a file and kept the original takes it again, unless that would make a second copy)
                    if (result == Moved || result == Copied && (!Move || Clash == CopyClash.KeepBoth)) names.Add(part.Name(i));
                    else if ((part.Flags[i] & Leave) == 0 && result != Skipped && !off(d, PartOf[d], i)) rest.Files++;
                }
                if (names.Count == 0) continue;
                bool all = names.Count == Count[d] && !loose;
                if (!all && rest.Done.TryGetValue(From[d], out var before)) names.UnionWith(before);
                rest.Done[From[d]] = all ? null : names;
            }
            if (NewNames != null)
                for (int d = 0; d < Folders; d++)
                    if ((FolderFlags[d] & FolderLoose) != 0)
                        for (int i = First[d], end = i + Count[d]; i < end; i++)
                            if (NewNames.TryGetValue(Key(PartOf[d], i), out string name)) rest.To[PathOf(d, Parts[PartOf[d]], i)] = name;
            return rest;
        }
#endif

        // Cross-drive immediate moves verify zero-shell protection synchronously at plan time
        // and run the full SHGetKnownFolderPath check during transfer, before any removal.
        internal List<(string Path, bool Folder)> DeferredSafety;

        internal static long Key(int part, int index) => ((long)part << 32) | (uint)index;

        int AddFolder(string from, string to, int parent, long created, long modified, uint attributes, byte flags)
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
                return d;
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
            FolderOnItself = "This folder is already there. Choose another destination:",
            FileOnItself = "This file is already there. Choose another destination:";

        /// <summary>
        /// Reads what the picked files and folders hold and what is in their way at <paramref name="target"/>.
        /// Throws <see cref="IOException"/> with words for the user when the run cannot be done at all.
        /// </summary>
        internal static CopyPlan Make(IList<string> sources, string target, CopyClash clash, int threads, CancellationToken ct,
            Action<long, long> progress = null, bool move = false, bool reportIgnoredPicks = false, bool deferShellSafety = false,
            bool duplicateInPlace = false
#if !NATIVE_PASTE
            , Earlier earlier = null
#endif
            ) =>
            StuckCalls.Guard(ct, calls => Make(sources, target, clash, threads, ct, progress, move, reportIgnoredPicks, deferShellSafety,
                duplicateInPlace, calls
#if !NATIVE_PASTE
                , earlier
#endif
                ));

        static CopyPlan Make(IList<string> sources, string target, CopyClash clash, int threads, CancellationToken ct,
            Action<long, long> progress, bool move, bool reportIgnoredPicks, bool deferShellSafety, bool duplicateInPlace, StuckCalls calls
#if !NATIVE_PASTE
            , Earlier earlier
#endif
            )
        {
            // GetFullPath alone resolves "\folder" or "D:folder" against the working directory.
            target = IgnoredPaths.Normalize(target) ?? throw new IOException("Choose a whole folder path for the destination.");
            var plan = new CopyPlan { Target = target, Clash = clash, Move = move };
#if !NATIVE_PASTE
            plan._earlier = earlier;
#endif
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
            var roots = new List<int>();
            List<(string Path, bool Folder, bool VerifiedLocal)> deferSafety = null;
            void CheckDeferred()
            {
                if (deferSafety == null) return;
                foreach (var item in deferSafety)
                {
                    string why = WhyNotMoved(item.Path, item.Folder);
                    if (why != null) throw new IOException("This is not moved. " + why + "\n" + item.Path);
                }
            }
            // A single directory read also classifies ordinary file moves. Keep every
            // protection check, even when ReadPicked has already checked each full path.
            int nameChars = 0;
            (ulong, ulong, ulong)? pickedFolder = null;
            bool canDuplicate = !move && (duplicateInPlace || clash == CopyClash.KeepBoth);
            var batch = sources.Count < 8 || sources.Count > 65536 ? null
                : ReadPicked(sources, canDuplicate ? null : target, ignored, ct, looseBy, out nameChars, out pickedFolder);
            for (int k = 0; (move || batch == null) && k < sources.Count; k++)
            {
                ct.ThrowIfCancellationRequested();
                string path = batch != null ? sources[k] : Full(sources[k]);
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
                        if (why != null) throw new IOException("This is not moved. " + why + "\n" + path);
                    }
                    else
                    {
                        string fast = SafetyFast.QuickMoveBlock(path, isDir);
                        if (fast != null) throw new IOException("This is not moved. " + fast + "\n" + path);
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
#if !NATIVE_PASTE
                    if (earlier != null && earlier.To.TryGetValue(path, out string went)) to = went;
#endif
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
                    roots.Add(plan.AddFolder(path, to, -1, info.Created, info.Modified,
                        (uint)attributes, SameDrive(path, link: false) ? FolderSame : (byte)0));
                }
                else
                {
                    // a link to a folder is copied as Windows copies it, as one item: it goes with the files
                    string folder = Path.GetDirectoryName(path);
                    if (folder == null) { plan.Missed(path, "It has no folder."); continue; }
                    bool here = string.Equals(Trim(folder), target, StringComparison.OrdinalIgnoreCase);
                    if (here && (!canDuplicate || isDir))
                    {
                        CheckDeferred();
                        throw new IOException(FileOnItself + "\n" + path);
                    }
                    if (!looseBy.TryGetValue(folder, out var list)) looseBy[folder] = list = new List<string>();
                    string name = Path.GetFileName(path), free = here ? name : Free(name, taken);
#if !NATIVE_PASTE
                    if (earlier != null && earlier.To.TryGetValue(path, out string named)) free = named;
#endif
                    if (free != name) looseNames[path] = free;
                    list.Add(name);
                }
            }
            foreach (var group in looseBy)
            {
                string dir = Trim(group.Key);
                bool same =
#if TESTS
                    !OtherDriveForTests &&
#endif
                    move && string.Equals(parentRoots != null && parentRoots.TryGetValue(dir, out string known)
                        ? known : VolumeInfo.GetVolumeRoot(dir), targetDrive, StringComparison.OrdinalIgnoreCase);
                int d = plan.AddFolder(dir, target, -1, 0, 0, 0, (byte)(FolderLoose | (same ? FolderSame : 0)));
                roots.Add(d);
            }

            // listing: start only as many workers as needed so loose files and flat folders avoid spawning idle OS threads
            // and multi-megabyte buffers; grow lazily up to maxWorkers when subdirectories are discovered.
            bool allLoose = roots.Count > 0, allCrossDrive = true;
            foreach (int r in roots)
            {
                if ((plan.FolderFlags[r] & FolderLoose) == 0) allLoose = false;
                if ((plan.FolderFlags[r] & FolderSame) != 0) allCrossDrive = false;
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
            if (allLoose) maxWorkers = Math.Max(1, Math.Min(maxWorkers, roots.Count));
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
                        return "This is not moved. " + why + "\n" + item.Path;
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
                var pickedTarget = looseBy.Count > 1 ? NamesThere(target, null, listToken, out plan.TargetId,
                    allLoose && taken.Count <= IndexLimit ? taken.Keys : null) : null;
                // A file from another folder must not replace a selected original, in either pick order.
                var originals = looseBy.Count > 1 && looseBy.TryGetValue(target, out var local)
                    ? new HashSet<string>(local, StringComparer.OrdinalIgnoreCase) : null;
                // Loose selections have a known size. Start near the average per worker and
                // grow as usual for long names or an uneven distribution between workers.
                int capacity = allLoose ? Math.Min(256, 1 + (sources.Count - 1) / maxWorkers) : 256;
                var parts = new Part[maxWorkers];
                var queue = new Queue<int>(roots);
                int busy = 0, started = 0;
                long files = 0, bytes = 0;
                Exception failure = null;

                if (maxWorkers == 1)
                {
                    parts[0] = batch == null ? new Part(capacity) : new Part(batch.Length, nameChars);
                    byte* buffer = (byte*)System.Runtime.InteropServices.Marshal.AllocHGlobal(ListBuffer);
                    try
                    {
                        while (queue.Count > 0)
                        {
                            listToken.ThrowIfCancellationRequested();
                            int d = queue.Dequeue();
                            List<string> names = (plan.FolderFlags[d] & FolderLoose) != 0 ? looseBy[plan.From[d]] : null;
                            plan.List(d, 0, parts[0], buffer, names, looseNames, pickedTarget, originals, queue, ref files, ref bytes, listToken, batch, pickedFolder);
                            progress?.Invoke(files, bytes);
                        }
                    }
                    finally { System.Runtime.InteropServices.Marshal.FreeHGlobal((IntPtr)buffer); }
                }
                else if (allLoose)
                {
                    // These groups cannot add child folders. Use the existing pool and hand out
                    // source folders by index without waiting on the recursive directory queue.
                    int next = -1;
                    System.Threading.Tasks.Parallel.For(0, maxWorkers, me =>
                    {
                        using var working = calls.Enter();
                        byte* buffer = null;
                        try
                        {
                            parts[me] = new Part(capacity);
                            for (int i; (i = Interlocked.Increment(ref next)) < roots.Count;)
                            {
                                listToken.ThrowIfCancellationRequested();
                                if (Volatile.Read(ref failure) != null) break;
                                if (buffer == null) buffer = (byte*)System.Runtime.InteropServices.Marshal.AllocHGlobal(ListBuffer);
                                int d = roots[i];
                                plan.List(d, me, parts[me], buffer, looseBy[plan.From[d]], looseNames, pickedTarget, originals, queue, ref files, ref bytes, listToken);
                                progress?.Invoke(Interlocked.Read(ref files), Interlocked.Read(ref bytes));
                            }
                        }
                        catch (Exception ex) { Interlocked.CompareExchange(ref failure, ex, null); }
                        finally { if (buffer != null) System.Runtime.InteropServices.Marshal.FreeHGlobal((IntPtr)buffer); }
                    });
                }
                else
                {
                    var tasksRun = new List<System.Threading.Tasks.Task>(Math.Min(maxWorkers, 16));
                    Action<int> runWorker = null;
                    void MaybeGrow()
                    {
                        // The caller can usually list one extra directory before another worker starts.
                        // Scale by four queued folders per worker on the thread pool so short trees
                        // avoid spawning a fresh OS thread per folder, while deep trees still widen.
                        if (failure != null || (started == 1 && queue.Count < 3 && files < 32)) return;
                        int want = Math.Min(maxWorkers, Math.Max(1, (queue.Count + busy + 3) / 4));
                        while (started < want && queue.Count > started - busy)
                        {
                            int me = started++;
                            parts[me] = new Part();
                            tasksRun.Add(System.Threading.Tasks.Task.Run(() => runWorker(me)));
                        }
                    }
                    runWorker = me =>
                    {
                        using var working = calls.Enter();
                        byte* buffer = (byte*)System.Runtime.InteropServices.Marshal.AllocHGlobal(ListBuffer);
                        try
                        {
                            for (;;)
                            {
                                int d;
                                lock (queue)
                                {
                                    MaybeGrow();
                                    while (queue.Count == 0 && busy > 0 && failure == null) Monitor.Wait(queue);
                                    if (queue.Count == 0 || failure != null) { Monitor.PulseAll(queue); return; }
                                    d = queue.Dequeue();
                                    busy++;
                                    MaybeGrow();
                                }
                                try
                                {
                                    listToken.ThrowIfCancellationRequested();
                                    List<string> names = null;
                                    if ((plan.FolderFlags[d] & FolderLoose) != 0) lock (plan) names = looseBy[plan.From[d]];
                                    plan.List(d, me, parts[me], buffer, names, looseNames, pickedTarget, originals, queue, ref files, ref bytes, listToken);
                                    progress?.Invoke(Interlocked.Read(ref files), Interlocked.Read(ref bytes));
                                }
                                catch (Exception ex) { lock (queue) failure ??= ex; }
                                finally { lock (queue) { busy--; MaybeGrow(); Monitor.PulseAll(queue); } }
                            }
                        }
                        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal((IntPtr)buffer); }
                    };
                    // Run worker 0 on the calling thread so a single flat folder spawns zero extra workers.
                    started = 1;
                    parts[0] = new Part();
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
                if (why != null) return "This is not moved. " + why + "\n" + item.Path;
            }
            return null;
        }

        static string WhyNotMoved(string path, bool folder)
        {
            if (IgnoredPaths.Current.Block(path, folder) is string ignored) return ignored;
            string why = Safety.CannotOrganize(path);
            if (why != null) return "It is " + why + ".";
            return Safety.WhyKept(path, folder) == null ? null
                : "Windows or a program needs it where it is" + (folder ? ", or something in it." : ".");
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
            if (string.IsNullOrEmpty(folder) || string.Equals(Trim(folder), excludedFolder, StringComparison.OrdinalIgnoreCase)) return null;
            string prefix = folder.EndsWith("\\", StringComparison.Ordinal) ? folder : folder + "\\";
            var names = new List<string>(count);
            var slots = new Dictionary<string, int>(count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                string path = sources[i];
                if (!path.StartsWith(prefix, StringComparison.Ordinal) || path.Length <= prefix.Length ||
                    path.IndexOf('\\', prefix.Length) >= 0 || path != Path.GetFullPath(path) || rules.Hides(path)) return null;
                string name = path.Substring(prefix.Length);
                if (name.Length > 255 || name.IndexOfAny(InvalidLeaf) >= 0 || slots.ContainsKey(name)) return null;
                nameChars += name.Length;
                slots.Add(name, i);
                names.Add(name);
            }
            if (OpenFolder(folder, out IntPtr handle) != 0) return null;
            byte* buffer = null;
            try
            {
                buffer = (byte*)System.Runtime.InteropServices.Marshal.AllocHGlobal(ListBuffer);
                var info = new Picked[count];
                bool invalid = false;
                int remaining = count;
                void Match(char* p, int n, long size, long created, long modified, uint attributes, uint tag)
                {
                    string name = new string(p, 0, n);
                    if (!slots.TryGetValue(name, out int index)) return;
                    if (names[index] != name || info[index].Attributes != 0 || attributes == 0 ||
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
                if (buffer != null) System.Runtime.InteropServices.Marshal.FreeHGlobal((IntPtr)buffer);
                Native.NtClose(handle);
            }
        }

        const int IndexLimit = 32;
        const int ListBuffer = 256 * 1024;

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
        internal static ICollection<string> FileNames(string folder) => NamesThere(folder, null, CancellationToken.None, out _)?.Keys;

        static Dictionary<string, (long Modified, long Size)> NamesThere(string path, byte* buffer, CancellationToken ct,
            out (ulong, ulong, ulong)? id, ICollection<string> selected = null)
        {
            id = null;
            if (OpenFolder(path, out IntPtr target) != 0) return null;
            bool own = buffer == null;
            try
            {
                id = CopyRun.WindowsCopyId(target);
                if (own) buffer = (byte*)System.Runtime.InteropServices.Marshal.AllocHGlobal(ListBuffer);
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
            finally
            {
                Native.NtClose(target);
                if (own && buffer != null) System.Runtime.InteropServices.Marshal.FreeHGlobal((IntPtr)buffer);
            }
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

        /// <summary>Lists one folder: its files into <paramref name="part"/>, its folders into the plan and the queue.
        /// A folder already at the destination is listed first, for the names that are taken.</summary>
        void List(int d, int partIndex, Part part, byte* buffer, List<string> only, Dictionary<string, string> newNames,
            Dictionary<string, (long Modified, long Size)> pickedTarget, HashSet<string> originals, Queue<int> queue,
            ref long files, ref long bytes, CancellationToken ct,
            Picked[] batch = null, (ulong, ulong, ulong)? pickedFolder = null)
        {
            string from, to;
            int parent;
            bool loose, same;
            lock (this)
            {
                from = From[d]; to = To[d]; parent = Parent[d];
                loose = (FolderFlags[d] & FolderLoose) != 0; same = (FolderFlags[d] & FolderSame) != 0;
            }
            bool duplicate = loose && string.Equals(from, to, StringComparison.OrdinalIgnoreCase);
            bool parentThere;
            lock (this) parentThere = parent < 0 || (FolderFlags[parent] & FolderThere) != 0;
            var there = loose ? pickedTarget : null;
            var destination = loose ? TargetId : null;
            if (parentThere && there == null) there = NamesThere(to, buffer, ct, out destination,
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
                lock (this) { FolderFlags[d] |= FolderWhole; PartOf[d] = partIndex; First[d] = part.Count; Count[d] = 0; }
                Interlocked.Increment(ref WholeFolders);
                return;
            }

            var rules = Rules;
            bool checkFrom = rules.Below(from), checkTo = rules.Below(to);
#if !NATIVE_PASTE
            HashSet<string> done = null;
            bool allDone = _earlier != null && _earlier.Done.TryGetValue(from, out done) && done == null;
#endif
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

                    void Take(char* name, int chars, long size, long created, long modified, uint attributes, uint tag)
                    {
                        if (checkFrom || checkTo)
                        {
                            string leaf = new string(name, 0, chars);
                            string path = Join(from, leaf);
                            if (checkFrom && rules.Hides(path)) return;
                            if (checkTo && rules.Hides(Join(to, loose && newNames.TryGetValue(path, out string given) ? given : leaf)))
                            {
                                Missed(path, IgnoredPaths.Reason);
                                return;
                            }
                        }
                        bool link = (attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 &&
                                    (tag & Native.IO_REPARSE_TAG_NAME_SURROGATE_BIT) != 0;
                        if ((attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0)
                        {
                            if (loose) { Missed(Join(from, new string(name, 0, chars)), "A link to a folder is not copied."); return; }
                            if (link) { Interlocked.Increment(ref LinksLeft); return; }   // leads elsewhere: not followed
                            string child = new string(name, 0, chars);
                            int sub = AddFolder(Join(from, child), Join(to, child), d, created, modified, attributes, same ? FolderSame : (byte)0);
                            lock (queue) { queue.Enqueue(sub); Monitor.Pulse(queue); }
                            return;
                        }
#if !NATIVE_PASTE
                        if (allDone || done != null && done.Contains(new string(name, 0, chars))) return;
#endif
                        const uint ownWay = Native.FILE_ATTRIBUTE_REPARSE_POINT | Native.FILE_ATTRIBUTE_ENCRYPTED |
                            Native.FILE_ATTRIBUTE_COMPRESSED | Native.FILE_ATTRIBUTE_SPARSE_FILE | Native.FILE_ATTRIBUTE_OFFLINE |
                            Native.FILE_ATTRIBUTE_RECALL_ON_OPEN | Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS;
                        // (tag: the size of a file's extended attributes where it is no link)
                        byte flags = (attributes & ownWay) != 0 || tag != 0 ? Special : (byte)0;
                        if (link) flags |= FileLink;
                        string renamed = null;
                        if (loose && newNames.Count > 0) newNames.TryGetValue(Join(from, new string(name, 0, chars)), out renamed);
                        if (renamed != null) flags |= Renamed;
                        // Keep these out of replacement review. The writer claims a free name on the actual folder.
                        if (duplicate || loose && originals != null && originals.Contains(renamed ?? new string(name, 0, chars)))
                            flags |= KeepPair;
                        else if (there != null && there.Count != 0 && there.TryGetValue(renamed ?? new string(name, 0, chars), out var taken))
                        {
                            flags |= There;
                            bool leave = Clash == CopyClash.Skip || Clash == CopyClash.ReplaceOlder && taken.Modified >= modified;
                            if (leave) flags |= Leave;
                            else if (Clash != CopyClash.KeepBoth)
                            {
                                Interlocked.Increment(ref Replaced);
                                Interlocked.Add(ref ReplacedBytes, taken.Size);
                                string leaf = new string(name, 0, chars);
                                var incoming = CopyRun.Snapshot(Join(from, leaf), modified, size);
                                var existing = CopyRun.Snapshot(Join(to, renamed ?? leaf), taken.Modified, taken.Size);
                                lock (this)
                                    (ReviewTargets ??= new Dictionary<long, (CopyRun.Approval, CopyRun.Approval)>())
                                        .Add(Key(partIndex, part.Count), (incoming, existing));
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
                            string name = only[i];
                            fixed (char* p = name) Take(p, name.Length, item.Size, item.Created, item.Modified, item.Attributes, item.Tag);
                        }
                    }
                    else if (only == null) Each(source, from, buffer, null, Take, ct);
                    else
                        foreach (string name in only)
                            if (One(source, from, buffer, name, Take, ct) == Listing.Empty) Missed(Join(from, name), "It is no longer there.");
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
                        if (exact)
                        {
                            if (next != 0 || chars != only.Length) return Listing.Empty;
                            for (int i = 0; i < chars; i++)
                                if (name[i] != pattern[i]) return Listing.Empty;
                        }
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
