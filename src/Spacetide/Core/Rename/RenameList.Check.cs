using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Rename
{
    // Whether what the list says still is so on the disk.  Windows' record of changes answers for the folders of a scan in a
    // moment; the others are read, a few at a time behind the list, and those of the names that change before a run at the
    // latest (Confirm).  Folders that are as the list has them only add what a scan does not know (when a file was made).
    // What differs is taken over into the list itself, by its owner and while nobody works out names from it.
    public sealed partial class RenameList
    {
        /// <summary>The columns that a read of the disk fills: the list's own, or those of the list being made.</summary>
        struct Columns
        {
            internal string[] Name;
            internal RareArray<string> Before;
            internal long[] Size, Modified, Created, Changed, FileId;
            internal FileFlags[] Flags;
            internal RareArray<FileTags> Tags;

            /// <summary>Whether an entry is the item of this row: a reread must not adopt another object that took a selected name.
            /// What comes from a scan was chosen by its name alone: a file that was saved anew since, which many programs do by
            /// putting another in its place, is still the one that was meant.</summary>
            internal bool Same(int i, in FolderEntry entry)
            {
                if ((Flags[i] & FileFlags.TypeFromDisk) == 0 && entry.IsFolder != ((Flags[i] & FileFlags.Directory) != 0)) return false;
                return (Flags[i] & FileFlags.FromScan) != 0 ||
                    (FileId[i] != 0 ? FileId[i] == entry.FileId || entry.FileId == 0 && Fits(i, entry) : Created[i] == 0 || Created[i] == entry.Created);
            }

            bool Fits(int i, in FolderEntry entry) =>
                entry.IsFolder || Modified[i] == 0 || Modified[i] == entry.Modified && (Size[i] < 0 || Size[i] == entry.Size);

            internal void Take(int i, in FolderEntry e, FileFlags marks)
            {
                // what it says of itself is read again once it has changed
                if (FileId[i] != e.FileId || Size[i] != e.Size || Modified[i] != e.Modified || Changed[i] != e.Changed ||
                    e.IsLink || e.IsCloudOnly != ((Flags[i] & FileFlags.CloudOnly) != 0)) Tags[i] = null;
                Name[i] = e.Name;   // as the disk spells it
                Size[i] = e.Size;
                Modified[i] = e.Modified;
                Created[i] = e.Created;
                Changed[i] = e.IsLink ? 0 : e.Changed;
                FileId[i] = e.FileId;
                Flags[i] = marks;
            }

            /// <summary>One row of a folder just read: found under its name, or under the one it had before a run that was undone, or gone.</summary>
            internal void Settle(int i, FolderRead r, RenameFolder folder, Dictionary<string, int> byName, bool[] listed, bool checkNames,
                Func<string, string> protect, Func<string, string> protectDirectory)
            {
                bool earlier = false;
                if (!byName.TryGetValue(Name[i], out int k) || listed[k] || !Same(i, r.Entries[k]))
                {
                    earlier = Before[i] != null && byName.TryGetValue(Before[i], out k) && !listed[k] && Same(i, r.Entries[k]);
                    if (!earlier) { Flags[i] |= FileFlags.Gone; return; }
                }
                listed[k] = true;
                var e = r.Entries[k];
                Take(i, e, Marks(e, folder, checkNames, protect, protectDirectory));
                if (earlier) Before[i] = null;   // it has its earlier name again
            }
        }

        Columns Own => new Columns { Name = Name, Before = Before, Size = Size, Modified = Modified, Created = Created, Changed = Changed, FileId = FileId, Flags = Flags, Tags = Tags };

        /// <summary>How often the disk was found to differ from the list since it was made. A plan knows the count it was made at.</summary>
        internal int Edits { get; private set; }

        internal bool IsUnsure(int folder) => Folders[folder].Trust >= FolderTrust.Scanned;

        /// <summary>How many of the listed items are no longer there.</summary>
        internal int Gone
        {
            get
            {
                int gone = 0;
                foreach (var flags in Flags)
                    if ((flags & FileFlags.Gone) != 0) gone++;
                return gone;
            }
        }

        /// <summary>The folders the disk has not been asked about, first to last.</summary>
        internal List<int> Unsure()
        {
            var unsure = new List<int>();
            for (int f = 0; f < Folders.Length; f++)
                if (IsUnsure(f)) unsure.Add(f);
            return unsure;
        }

        /// <summary>
        /// Asks Windows' record of changes which folders something happened in since they were last looked at. Those are
        /// to be read, and the others of a scan are as it had them. With <paramref name="again"/>, folders the
        /// record does not speak for are to be read again too.
        /// </summary>
        internal void AskChanges(bool again, CancellationToken ct)
        {
            var answers = new Dictionary<ScannedFolders, bool[]>();
            ImportPoint(ct);
            for (int f = 0; f < Folders.Length; f++)   // (to the end: what the record said is not asked for a second time)
            {
                var folder = Folders[f];
                bool[] changed = null;
                if (folder.Scan != null && !answers.TryGetValue(folder.Scan, out changed)) answers[folder.Scan] = changed = folder.Scan.ChangedSince();
                if (changed == null) { if (again) folder.Trust = FolderTrust.Stale; }
                else if (changed[folder.Number]) folder.Trust = FolderTrust.Stale;
                else if (folder.Trust == FolderTrust.Scanned) folder.Trust = FolderTrust.Unchanged;
            }
        }

        /// <summary>
        /// Reads folders and holds them against the list. A folder that is as listed is sure from now on, and its items
        /// say when they were made; one that is not comes back with what was read, for <see cref="TakeOver"/>.
        /// </summary>
        internal List<(int Folder, FolderRead Read)> Compare(IList<int> folders, Func<string, string> protect, Func<string, string> protectDirectory,
            CancellationToken ct, ImportProgress progress = null)
        {
            if (progress != null) Volatile.Write(ref progress.FoldersTotal, folders.Count);
            var (_, first, next) = IndexNames(ct);
            var differ = new FolderRead[folders.Count];
            void One(int k, IntPtr buffer, ref (int Capacity, Dictionary<string, int> Names) scratch)
            {
                ImportPoint(ct);
                int f = folders[k];
                bool? keeps = null;
                string path = Folders[f].Path;
                var read = new FolderRead { Path = path, Entries = FolderListing.List(path, buffer, ct, ref keeps), KeepsIds = keeps, Why = protect?.Invoke(Folders[f].PathOf("x")) };
                if (!IsAsListed(f, read, first[f], next, ref scratch, protect, protectDirectory, ct)) differ[k] = read;
                if (progress != null) Interlocked.Increment(ref progress.FoldersRead);
            }
            if (folders.Count < 4)
            {
                (int, Dictionary<string, int>) scratch = default;
                for (int k = 0; k < folders.Count; k++) One(k, IntPtr.Zero, ref scratch);
            }
            else Parallel.For<(IntPtr Buffer, (int, Dictionary<string, int>) Scratch)>(0, folders.Count,
                new ParallelOptions { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount), CancellationToken = ct },
                () => (FolderListing.AllocateBuffer(), default),
                (k, _, own) => { One(k, own.Buffer, ref own.Scratch); return own; }, own => Marshal.FreeHGlobal(own.Buffer));
            ImportPoint(ct);
            var found = new List<(int, FolderRead)>();
            for (int k = 0; k < differ.Length; k++)
                if (differ[k] != null) found.Add((folders[k], differ[k]));
            return found;
        }

        static void ByName(FolderRead r, ref (int Capacity, Dictionary<string, int> Names) scratch, CancellationToken ct)
        {
            // One table per worker. Do not keep clearing a huge one for small folders that happen to follow it.
            int entries = r.Entries.Count;
            if (scratch.Names == null || entries > scratch.Capacity || entries < scratch.Capacity / 4)
                scratch = (entries, new Dictionary<string, int>(entries, NameComparer.Instance));
            else scratch.Names.Clear();
            for (int k = 0; k < entries; k++)
            {
                if ((k & 4095) == 0) ImportPoint(ct);
                scratch.Names[r.Entries[k].Name] = k;
            }
        }

        bool IsAsListed(int f, FolderRead r, int first, int[] next, ref (int Capacity, Dictionary<string, int> Names) scratch,
            Func<string, string> protect, Func<string, string> protectDirectory, CancellationToken ct)
        {
            var folder = Folders[f];
            if (r.Entries == null) return false;
            ByName(r, ref scratch, ct);
            var byName = scratch.Names;
            if ((byName.Count != r.Entries.Count ? Twins : r.Why) != folder.Why) return false;
            var rows = Own;
            bool checkNames = CheckNames(folder.Path, protect);
            var at = new int[r.Entries.Count];   // the row of each entry, counted from 1
            int listed = 0, looked = 0;
            for (int i = first; i >= 0; i = next[i])
            {
                if ((looked++ & 1023) == 0) ImportPoint(ct);
                bool there = byName.TryGetValue(Name[i], out int k);
                if ((Flags[i] & FileFlags.Gone) != 0)
                {
                    if (there || Before[i] != null && byName.ContainsKey(Before[i])) return false;
                    continue;
                }
                if (!there || at[k] != 0) return false;
                var e = r.Entries[k];
                bool directory = e.IsFolder;
                if (!string.Equals(e.Name, Name[i], StringComparison.Ordinal) || !rows.Same(i, e) ||
                    !directory && (Size[i] >= 0 && Size[i] != e.Size || Modified[i] != e.Modified) ||
                    directory && folder.Filled && Modified[i] != e.Modified ||
                    (Flags[i] & ~FileFlags.FromScan) != Marks(e, folder, checkNames, protect, protectDirectory)) return false;
                at[k] = i + 1;
                listed++;
            }
            if (folder.Others.Count != r.Entries.Count - listed) return false;
            for (int k = 0; k < at.Length; k++)
                if (at[k] == 0 && !folder.Others.Contains(r.Entries[k].Name)) return false;
            for (int k = 0; k < at.Length; k++)
                if (at[k] > 0) Fill(at[k] - 1, r.Entries[k]);
            folder.Filled = true;
            folder.Trust = FolderTrust.Read;
            return true;
        }

        // What a scan leaves open of a row, from the entry it is. (What the file says of itself stays: nothing else about it is new.)
        void Fill(int i, in FolderEntry e)
        {
            if (e.FileId != 0) FileId[i] = e.FileId;
            if (e.IsFolder || Size[i] < 0) Size[i] = e.Size;
            if (e.IsFolder || Modified[i] == 0) Modified[i] = e.Modified;
            Created[i] = e.Created;
            Changed[i] = e.IsLink ? 0 : e.Changed;
            Flags[i] &= ~FileFlags.FromScan;
        }

        /// <summary>
        /// Takes over what was found to differ: the rows of these folders as the disk has them, gone ones marked, and what else
        /// is in each. In place, so a list of millions is not copied for one new file: nobody may be working from the list meanwhile.
        /// True when a listed folder has its earlier name again: what is listed inside it is found with <see cref="Refresh"/>.
        /// </summary>
        internal bool TakeOver(List<(int Folder, FolderRead Read)> differing, Func<string, string> protect, Func<string, string> protectDirectory, CancellationToken ct)
        {
            if (differing.Count == 0) return false;
            var (_, first, next) = IndexNames(ct);
            var rows = Own;
            bool back = false;
            (int, Dictionary<string, int> Names) scratch = default;
            foreach (var (f, r) in differing)
            {
                var folder = Folders[f];
                folder.Trust = FolderTrust.Read;
                folder.Filled = true;
                if (r.Entries == null)
                {
                    folder.Why = NotRead;
                    folder.Others = NameSet.None;
                    // (one that is there and keeps its content to itself holds the items still)
                    if (System.IO.Directory.Exists(Organize.Organizer.Long(r.Path))) continue;
                    for (int i = first[f]; i >= 0; i = next[i]) Flags[i] |= FileFlags.Gone;
                    continue;
                }
                ByName(r, ref scratch, ct);
                folder.Why = scratch.Names.Count != r.Entries.Count ? Twins : r.Why;
                var listed = new bool[r.Entries.Count];
                bool checkNames = CheckNames(folder.Path, protect);
                for (int i = first[f]; i >= 0; i = next[i])
                    if (Before[i] != null && IsDirectory(i) && !scratch.Names.ContainsKey(Name[i]) && scratch.Names.ContainsKey(Before[i]))
                    {
                        Flags[i] |= FileFlags.Gone;
                        back = true;
                    }
                    else rows.Settle(i, r, folder, scratch.Names, listed, checkNames, protect, protectDirectory);
                NameSet others = null;
                for (int k = 0; k < listed.Length; k++)
                    if (!listed[k]) (others ??= new NameSet(1)).Add(r.Entries[k].Name);
                folder.Others = others ?? NameSet.None;
            }
            _index = null;   // (a name may be another one now)
            _orderedFilesFrom = int.MaxValue;
            Edits++;
            return back;
        }

        /// <summary>
        /// Before a run: what the plan goes by is so on the disk now, for the folders of every name it changes. Asked of
        /// Windows' record of changes, and where that cannot say, of the folders. True: the list had to change, and the
        /// names are to be worked out again.
        /// </summary>
        internal bool Confirm(RenamePlan plan, Func<string, string> protect, Func<string, string> protectDirectory, CancellationToken ct, ImportProgress progress = null)
        {
            // A previous preview or confirmation is not evidence that the names are still free.
            AskChanges(again: true, ct);
            var read = new List<int>();
            for (int f = 0; f < plan.Order.Length; f++)
            {
                if ((f & 1023) == 0) ImportPoint(ct);
                var order = plan.Order[f];
                if (order == null) continue;
                bool unsure = IsUnsure(f);
                // A run knows a file by its id and size, or by when it was made. One that a scan told none of that of is looked at first.
                for (int k = 0; k < order.Length && !unsure && !Folders[f].Filled; k++)
                    unsure = FileId[order[k]] == 0 || Size[order[k]] < 0;
                if (unsure) read.Add(f);
            }
            if (read.Count == 0) return false;
            var differing = Compare(read, protect, protectDirectory, ct, progress);
            if (differing.Count == 0) return false;
            ct.ThrowIfCancellationRequested();
            TakeOver(differing, protect, protectDirectory, CancellationToken.None);
            return true;
        }

        // ------------------------------------------------------------------ what only the disk says

        /// <summary>Whether a rule asks this row something its scan does not say: when it was made, the size of a further name of a file, a folder's own date.</summary>
        internal bool Lacks(int i, RuleSet rules) => !Folders[Folder[i]].Filled &&
            (rules.NeedsCreated && Created[i] == 0 || rules.NeedsSize && Size[i] < 0 || rules.NeedsModified && Modified[i] == 0 && IsDirectory(i));

        internal bool AnyUnfilled()
        {
            foreach (var folder in Folders)
                if (!folder.Filled && folder.Trust != FolderTrust.Read) return true;
            return false;
        }

        /// <summary>
        /// Reads the folders of the rows a rule asks for what their scan does not say. A live preview reads those of a few names
        /// on screen (<see cref="RenamePlan.TagPreview.SampleSize"/>) and leaves the others for when all names are wanted.
        /// </summary>
        internal void ReadMissing(RuleSet rules, FileState[] state, RenamePlan.TagPreview preview, CancellationToken ct)
        {
            if (!rules.NeedsCreated && !rules.NeedsSize && !rules.NeedsModified) return;
            var folders = new List<int>();
            var taken = new HashSet<int>();
            int sample = preview?.SampleSize ?? 0;
            bool all = sample == 0;
            for (int i = 0; i < Count; i++)
            {
                if ((i & 4095) == 0) ct.ThrowIfCancellationRequested();
                if (state[i] != FileState.Ready || !Lacks(i, rules)) continue;
                int f = Folder[i];
                if (all || taken.Contains(f) || i == preview.First || sample > 0 && i >= preview.PageStart)
                {
                    if (!all && i >= preview.PageStart) sample--;
                    if (taken.Add(f)) folders.Add(f);
                }
            }
            if (folders.Count == 0) return;
            if (preview != null) (preview.Folders, preview.Total) = (true, folders.Count);
            var (_, first, next) = IndexNames(ct);
            var rows = Own;
            void One(int k, IntPtr buffer)
            {
                ct.ThrowIfCancellationRequested();
                var folder = Folders[folders[k]];
                bool? keeps = null;
                var entries = FolderListing.List(folder.Path, buffer, ct, ref keeps);
                if (entries != null)
                {
                    var byName = new Dictionary<string, int>(entries.Count, NameComparer.Instance);
                    for (int e = 0; e < entries.Count; e++) byName[entries[e].Name] = e;
                    for (int i = first[folders[k]]; i >= 0; i = next[i])
                        if (byName.TryGetValue(Name[i], out int e) && rows.Same(i, entries[e]) &&
                            (entries[e].IsFolder || Modified[i] == entries[e].Modified && (Size[i] < 0 || Size[i] == entries[e].Size))) Fill(i, entries[e]);
                }
                folder.Filled = true;
                if (preview != null) Interlocked.Increment(ref preview.Read);
            }
            if (folders.Count < 4)
                for (int k = 0; k < folders.Count; k++) One(k, IntPtr.Zero);
            else Parallel.For(0, folders.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount), CancellationToken = ct },
                FolderListing.AllocateBuffer, (k, _, buffer) => { One(k, buffer); return buffer; }, Marshal.FreeHGlobal);
            if (preview != null) (preview.Folders, preview.Total, preview.Read) = (false, 0, 0);
            if (all) return;
            for (int i = 0; i < Count; i++)
            {
                if ((i & 4095) == 0) ct.ThrowIfCancellationRequested();
                if (state[i] != FileState.Ready) continue;
                if (Lacks(i, rules))
                {
                    state[i] = FileState.Pending;
                    preview.Pending++;
                }
                else if (taken.Contains(Folder[i])) preview.Sampled++;
            }
        }
    }
}
