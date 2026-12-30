using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core.Scanning;

namespace Spacetide.Core.Rename
{
    /// <summary>How sure what a list says of a folder is.</summary>
    enum FolderTrust : byte
    {
        /// <summary>It was read from the disk.</summary>
        Read,
        /// <summary>It is as the scan had it, and nothing happened in it since: Windows' record of changes says so.</summary>
        Unchanged,
        /// <summary>It is as the scan had it, and nobody was asked since.</summary>
        Scanned,
        /// <summary>Something happened in it since, or nobody can say: it is to be read.</summary>
        Stale,
    }

    /// <summary>
    /// The folders a list took from one scan of a drive: which is which for Windows, and up to where Windows' record of
    /// changes was read.  From that record the list learns in a moment which of its folders have to be looked at again,
    /// where opening every one of them takes a hard disk minutes.
    /// </summary>
    sealed class ScannedFolders
    {
        readonly string _volume;
        readonly ulong _journal;
        long _usn;
        Dictionary<long, long> _open;     // files that were being written: more happens to them unrecorded until they are closed
        readonly long[] _id;              // each folder's id, and the folder it is in (by number, before it; -1: the scan's top)
        readonly int[] _up;

        internal ScannedFolders(FileTree tree, long[] id, int[] up)
        {
            _volume = tree.VolumeRoot;
            (_id, _up) = (id, up);
            _open = tree.OpenFiles;
            if (tree.Mft != null && tree.Mft.JournalId != 0) (_journal, _usn) = (tree.Mft.JournalId, tree.Mft.OverlapUsn);
            else (_journal, _usn) = (tree.JournalId, tree.JournalUsn);
        }

        /// <summary>
        /// Which folders something happened in since this was last asked (or since the scan), by their numbers - those
        /// that were moved, and all inside them, among them.  Null: Windows cannot say.
        /// </summary>
        internal bool[] ChangedSince()
        {
            if (_journal == 0) return null;
            var changes = UsnJournal.ReadSince(_volume, _journal, _usn, _open, out _, collectMoved: true);
            if (changes == null) return null;
            (_usn, _open) = (changes.End.Usn, changes.OpenFiles);
            var writing = new HashSet<long>(changes.OpenFiles.Values);
            var changed = new bool[_id.Length];
            var moved = changes.MovedFolders.Count > 0 ? new bool[_id.Length] : null;
            for (int k = 0; k < changed.Length; k++)
            {
                long id = _id[k];
                if (moved != null) moved[k] = _up[k] >= 0 && moved[_up[k]] || changes.MovedFolders.Contains(id);
                changed[k] = id == 0 || moved != null && moved[k] || changes.Parents.Contains(id) || writing.Contains(id);
            }
            return changed;
        }
    }

    // How a list is made from a scan: at once, and with the disk left alone.  The names, sizes, dates and ids of the scan are
    // the rows, and what else the scan has in each folder are the names that are taken there.  Whether all of it still is so
    // is found out behind the list, and at the latest before anything is renamed (RenameList.Check.cs).
    public sealed partial class RenameList
    {
        const string NotRead = "its folder no longer exists or cannot be opened";
        const string Twins = "this folder has names that differ only in letter case";

        /// <summary>The scan of one drive that knows the ids of its entries, for the entries of a scan of several drives.</summary>
        sealed class Identities
        {
            internal FileTree Tree;
            internal int[] Order;      // null: the entries have the same numbers in both
            internal int First, Top;   // else: the first entry below the part's top entry, and that one; all of them stand in this order

            internal int NodeOf(int node) => Order == null ? node : node == Top ? Order[0] : (uint)(node - First + 1) < (uint)Order.Length ? Order[node - First + 1] : -1;
        }

        // A set's entries carry no ids. The scan of each drive it was put together from has them, while the set keeps it.
        static Identities[] IdentitiesOf(FileTree scan, List<int> folders)
        {
            if (!scan.IsSet) return new[] { new Identities { Tree = scan } };
            var drives = scan.RefreshDrives;
            if (drives == null || scan.RefreshDrivesVersion != scan.Version) return Array.Empty<Identities>();
            var found = new List<Identities>();
            foreach (int top in scan.Children(scan.Root))
            {
                if (scan.ChildCount[top] == 0) continue;
                int first = scan.ChildList[scan.ChildStart[top]], end = first + scan.Files[top] + scan.Dirs[top];
                if (!folders.Exists(node => node == top || node >= first && node < end)) continue;
                string path = scan.GetPath(top);
                var drive = drives.Values.FirstOrDefault(d => d.VolumeRoot.Length > 0 && path.StartsWith(d.VolumeRoot, StringComparison.OrdinalIgnoreCase));
                int own = drive != null && scan.MatchesDrive(drive.VolumeRoot) ? drive.FindByPath(path) : -1;
                if (own < 0) continue;
                var order = drive.InCopyOrder(own);
                if (order.Length - 1 == end - first) found.Add(new Identities { Tree = drive, Order = order, Top = top, First = first });
            }
            return found.ToArray();
        }

        /// <summary>Adds entries of a scan in the order they were selected. Nothing is read from the disk.</summary>
        internal RenameList AddScanned(FileTree tree, IList<int> nodes, Func<string, string> protect, Func<string, string> protectDirectory,
            CancellationToken ct, ImportProgress progress = null)
        {
            const NodeFlags NotThere = NodeFlags.Deleted | NodeFlags.Virtual | NodeFlags.Metadata;
            int version = tree.Version;
            ImportPoint(ct);
            var scan = tree.Source.FullIndex;    // with what is hidden from the lists: those names are taken too
            var options = new ParallelOptions { CancellationToken = ct };

            // Each entry's folder, numbered in the order they first come.
            var number = new int[scan.DirCount];
            var parents = new List<int>();
            var place = new int[nodes.Count];       // the folder of each selected entry, counted from 1; 0: it does not come
            var chosen = new uint[(tree.Count + 31) >> 5];
            string[] names = null;                  // (the top of a scan is named by its path)
            var tops = new List<(int At, string Folder)>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if ((i & 4095) == 0)
                {
                    if (progress != null) Volatile.Write(ref progress.Grouped, i);
                    ImportPoint(ct);
                }
                int node = nodes[i];
                if ((uint)node >= (uint)tree.Count || tree.Has(node, NotThere) || (chosen[node >> 5] & (1u << node)) != 0) continue;
                int parent = tree.Parent[node];
                if (node == tree.Root || parent < 0 || tree.Has(parent, NodeFlags.Virtual))
                {
                    if (!tree.IsAlive(node)) continue;
                    string path = tree.GetPath(node), folder = FileTree.FolderOf(path), name = FileTree.NameIn(path);
                    if (folder.Length == 0 || name.Length == 0) continue;
                    (names ??= new string[nodes.Count])[i] = name;
                    tops.Add((i, folder));
                    continue;
                }
                chosen[node >> 5] |= 1u << node;
                int slot = scan._dirIndex.DirSlotOf(parent);
                if (number[slot] == 0)
                {
                    parents.Add(parent);
                    number[slot] = parents.Count;
                }
                place[i] = number[slot];
            }
            var paths = new string[parents.Count];
            Parallel.For(0, parents.Count, options, f =>
            {
                if ((f & 255) == 0) ImportPoint(ct);
                if (tree.IsAlive(parents[f])) paths[f] = tree.GetPath(parents[f]);
            });

            // Which folder of the list each of them is: one it has already, or a new one.
            var folders = new List<RenameFolder>(Folders);
            var from = new List<int>(new int[Folders.Length]);   // the scan's entry of each folder of the list, counted from 1; 0: none
            var byPath = new Dictionary<string, int>(folders.Count + parents.Count, StringComparer.OrdinalIgnoreCase);
            for (int f = 0; f < folders.Count; f++) byPath[folders[f].Path] = f;
            int FolderAt(string path, int parent)
            {
                if (!byPath.TryGetValue(path, out int f))
                {
                    byPath[path] = f = folders.Count;
                    folders.Add(new RenameFolder { Path = path });
                    from.Add(0);
                }
                if (parent >= 0) from[f] = parent + 1;
                return f;
            }
            var into = new int[parents.Count];
            for (int f = 0; f < into.Length; f++)
            {
                if ((f & 4095) == 0) ImportPoint(ct);
                into[f] = paths[f] == null ? -1 : FolderAt(paths[f], parents[f]);
            }
            foreach (var (at, folder) in tops) place[at] = -1 - FolderAt(folder, -1);

            // The selected entries folder by folder, each folder's in the order they were selected.
            var first = new int[folders.Count + 1];
            int candidates = 0;
            for (int i = 0; i < place.Length; i++)
            {
                int f = place[i] > 0 ? into[place[i] - 1] : -1 - place[i];
                if (place[i] == 0 || f < 0) { place[i] = -1; continue; }
                place[i] = f;
                first[f + 1]++;
                candidates++;
            }
            if (progress != null)
            {
                Volatile.Write(ref progress.Candidates, candidates);
                Volatile.Write(ref progress.Grouped, nodes.Count);
            }
            ImportPoint(ct);
            if (candidates == 0) return this;
            for (int f = 0; f < folders.Count; f++) first[f + 1] += first[f];
            var items = new int[candidates];
            var next = (int[])first.Clone();
            for (int i = 0; i < place.Length; i++)
                if (place[i] >= 0) items[next[place[i]]++] = i;
            List<int>[] have = null;   // the rows the list had in the folders that get more
            if (Count > 0)
            {
                have = new List<int>[Folders.Length];
                for (int i = 0; i < Count; i++)
                {
                    if ((i & 4095) == 0) ImportPoint(ct);
                    int f = Folder[i];
                    if (first[f + 1] > first[f]) (have[f] ??= new List<int>()).Add(i);
                }
            }

            var made = folders.ToArray();
            var single = new bool[made.Length];   // its files are asked for one by one whether they are protected

            // Names and what else is in each folder. A name the list has already, or one that is there twice in other letters, does not come again.
            names ??= new string[nodes.Count];
            int added = 0;
            void NamesIn(int f, HashSet<string> all)
            {
                ImportPoint(ct);
                int start = first[f], end = first[f + 1];
                if (start == end) return;
                all.Clear();
                var old = f < Folders.Length ? Folders[f] : null;
                var rows = have != null && old != null ? have[f] : null;
                if (rows != null)
                    foreach (int i in rows)
                        if ((Flags[i] & FileFlags.Gone) == 0) all.Add(Name[i]);
                int here = all.Count, take = 0;
                bool twins = false;
                for (int k = start; k < end; k++)
                {
                    if (((k - start) & 1023) == 1023) ImportPoint(ct);
                    int i = items[k];
                    string name = names[i] ??= scan.GetName(nodes[i]);
                    if (all.Add(name)) take++;
                    else
                    {
                        // (with rows of before the name is most likely one of theirs)
                        twins |= here == 0;
                        names[i] = null;
                        place[i] = -1;
                    }
                }
                NameSet others = null;
                int parent = from[f] - 1;
                if (parent >= 0)
                {
                    int s = scan.ChildStart[parent], n = scan.ChildCount[parent];
                    if (n > end - start || rows != null)
                        for (int k = 0; k < n; k++)
                        {
                            if ((k & 1023) == 1023) ImportPoint(ct);
                            int child = scan.ChildList[s + k];
                            if ((chosen[child >> 5] & (1u << child)) != 0 || scan.Has(child, NotThere)) continue;
                            string name = scan.GetName(child);
                            if (all.Add(name)) (others ??= new NameSet(n - here - take)).Add(name);
                            else twins |= rows == null;
                        }
                }
                if (old != null)
                    foreach (string name in old.Others.Names)
                        if (all.Add(name)) (others ??= new NameSet(1)).Add(name);
                var folder = made[f];
                if (old != null) made[f] = folder = old.With(old.Path, others ?? NameSet.None);
                else folder.Others = others ?? NameSet.None;
                // (rows it had before the scan are not spoken for by what happened since)
                folder.Trust = rows == null ? FolderTrust.Scanned : FolderTrust.Stale;
                folder.Filled = false;
                folder.Why = protect?.Invoke(folder.PathOf("x")) ?? (twins || old?.Why == Twins ? Twins : null);
                single[f] = CheckNames(folder.Path, protect);
                if (progress != null) Interlocked.Add(ref progress.Prepared, end - start);
                Interlocked.Add(ref added, take);
            }
            HashSet<string> Scratch() => new HashSet<string>(NameComparer.Instance);
            if (candidates < 4000)
            {
                var all = Scratch();
                for (int f = 0; f < made.Length; f++) NamesIn(f, all);
            }
            else Parallel.ForEach(Partitioner.Create(0, made.Length, Math.Max(1, Math.Min(64, made.Length / 64))), options, Scratch, (range, _, all) =>
            {
                for (int f = range.Item1; f < range.Item2; f++)
                {
                    NamesIn(f, all);
                    if (first[f + 1] - first[f] > 20000) all = Scratch();   // (clearing it costs its largest size each time)
                }
                return all;
            }, _ => { });
            ImportPoint(ct);
            if (added == 0) return this;

            // The folders' ids and the ids of what they are in, for Windows' record of changes.
            var sources = IdentitiesOf(scan, parents);
            var source = new int[parents.Count];   // which scan of a drive knows each folder, counted from 1
            var numbers = new int[parents.Count];
            for (int s = 0; s < sources.Length; s++)
            {
                var scanned = NumberFolders(scan, sources[s], s + 1, parents, into, source, numbers, ct);
                for (int p = 0; p < source.Length && scanned != null; p++)
                    if (source[p] == s + 1) (made[into[p]].Scan, made[into[p]].Number) = (scanned, numbers[p]);
            }

            // When every selected entry joins an empty list, its place and folder are final already.
            bool inOrder = Count == 0 && added == nodes.Count;
            var list = Sized(Count + added, inOrder ? names : null, inOrder ? place : null);
            list.Folders = made;
            CopyRowsTo(list, Own, ct);
            void CopyScanned(int i, int to)
            {
                int node = nodes[i], f = place[i];
                if (!inOrder)
                {
                    list.Name[to] = names[i];
                    list.Folder[to] = f;
                }
                var flags = scan.Flags[node];
                bool directory = (flags & NodeFlags.Directory) != 0;
                list.Flags[to] = FileFlags.FromScan | Marks(flags, list.Name[to], made[f], single[f], protect, protectDirectory);
                int parent = scan.Parent[node], n = parent < 0 ? 0 : number[scan._dirIndex.DirSlotOf(parent)], own = node;
                var ids = n > 0 && source[n - 1] > 0 ? sources[source[n - 1] - 1] : null;
                if (ids?.Order != null && ((own = ids.NodeOf(node)) < 0 || !scan.SameName(node, ids.Tree, own))) ids = null;
                if (ids != null) list.FileId[to] = ids.Tree.IdentityOf(own);
                // (a folder's date in a scan is that of the newest thing in it)
                list.Modified[to] = !directory ? scan.Modified[node] : ids?.Tree.Mft?.TimeOf(own) ?? 0;
                list.Size[to] = directory ? 0 : (flags & NodeFlags.LinkDuplicate) != 0 ? -1 : scan.Size[node];
            }
            if (inOrder && added >= 4000)
                Parallel.ForEach(Partitioner.Create(0, nodes.Count, 4096), options, range =>
                {
                    ImportPoint(ct);
                    for (int i = range.Item1; i < range.Item2; i++) CopyScanned(i, i);
                });
            else
            {
                int at = Count;
                for (int i = 0; i < nodes.Count; i++)
                {
                    if ((i & 4095) == 0) ImportPoint(ct);
                    if (names[i] != null && place[i] >= 0) CopyScanned(i, at++);
                }
            }
            ImportPoint(ct);
            if (version != tree.Version) throw new System.IO.IOException("The scan changed. Select those items again.");
            return list;
        }

        // These folders of one drive, and the folders they are in up to the top: their ids, each after the one it is in. What is
        // not on this drive is left out, and so are (into) those the list does not take. Null: none of them is.
        static ScannedFolders NumberFolders(FileTree scan, Identities ids, int source, List<int> parents, int[] into, int[] known, int[] number, CancellationToken ct)
        {
            var drive = ids.Tree;
            var at = new int[drive.DirCount];   // each folder's number, counted from 1
            var id = new List<long>();
            var up = new List<int>();
            var way = new Stack<int>();
            bool any = false;
            for (int p = 0; p < parents.Count; p++)
            {
                if ((p & 4095) == 0) ImportPoint(ct);
                if (into?[p] < 0 || known[p] != 0) continue;
                int node = parents[p], own = ids.NodeOf(node);
                if (own < 0) continue;
                for (; own >= 0 && at[drive._dirIndex.DirSlotOf(own)] == 0; own = own == drive.Root ? -1 : drive.Parent[own]) way.Push(own);
                int above = own < 0 ? 0 : at[drive._dirIndex.DirSlotOf(own)];
                while (way.Count > 0)
                {
                    own = way.Pop();
                    id.Add(drive.IdentityOf(own));
                    up.Add(above - 1);
                    at[drive._dirIndex.DirSlotOf(own)] = above = id.Count;
                }
                own = ids.NodeOf(node);
                if (ids.Order != null && node != ids.Top && !scan.SameName(node, drive, own)) continue;
                known[p] = source;
                number[p] = at[drive._dirIndex.DirSlotOf(own)] - 1;
                any = true;
            }
            return any ? new ScannedFolders(drive, id.ToArray(), up.ToArray()) : null;
        }

        /// <summary>
        /// A folder of a scan with everything below it, as it is on the disk now: the folders nothing happened in since are as the
        /// scan has them (<c>Same</c>), and only the others are read, where reading all of a drive takes a hard disk minutes.  It
        /// goes into the folders <see cref="ReadWhole"/> goes into.  Null: Windows cannot say what happened, or it was that
        /// much that everything may as well be read.
        /// </summary>
        internal static (List<int> Same, List<FolderRead> Read)? ReadChanged(FileTree tree, int folder, Func<string, string> isProtected, CancellationToken ct, Action<int> found = null)
        {
            int version = tree.Version;
            bool Enters(int node) => tree.IsDir(node) && tree.IsAlive(node) && !tree.Has(node, NodeFlags.Virtual | NodeFlags.Metadata | NodeFlags.Junction) &&
                !(tree.Has(node, NodeFlags.Hidden) && tree.Has(node, NodeFlags.System));
            if (tree.Has(folder, NodeFlags.Junction)) return null;
            var all = new List<int> { folder };
            for (int k = 0; k < all.Count; k++)
            {
                if ((k & 1023) == 0) ImportPoint(ct);
                foreach (int child in tree.Children(all[k]))
                    if (Enters(child)) all.Add(child);
            }
            var scan = tree.Source.FullIndex;
            ScanCache.OpenDrives(scan);
            var sources = IdentitiesOf(scan, all);
            int[] known = new int[all.Count], number = new int[all.Count];
            var changed = new List<int>();
            for (int s = 0; s < sources.Length; s++)
            {
                if (NumberFolders(scan, sources[s], s + 1, all, null, known, number, ct) is not ScannedFolders scanned) continue;
                if (scanned.ChangedSince() is not bool[] since) return null;
                for (int k = 0; k < all.Count; k++)
                    if (known[k] == s + 1 && since[number[k]]) changed.Add(k);
            }
            if (Array.IndexOf(known, 0) >= 0 || changed.Count > all.Count / 2) return null;
            var reads = ReadBatch(changed.ConvertAll(k => tree.GetPath(all[k])), isProtected, ct, null);
            var now = new Dictionary<int, FolderRead>(reads.Count);
            for (int k = 0; k < reads.Count; k++) now[all[changed[k]]] = reads[k];

            var same = new List<int>(all.Count - changed.Count);
            var read = new List<FolderRead>();
            var pending = new Stack<int>();
            pending.Push(folder);
            var rules = IgnoredPaths.Current;
            while (pending.Count > 0)
            {
                int at = pending.Pop();
                if ((same.Count & 1023) == 0) ImportPoint(ct);
                if (!now.TryGetValue(at, out var r))
                {
                    same.Add(at);
                    foreach (int child in tree.Children(at))
                        if (Enters(child)) pending.Push(child);
                    continue;
                }
                if (r.Entries == null) continue;
                read.Add(r);
                found?.Invoke(r.Entries.Count);
                var here = new RenameFolder { Path = r.Path };
                foreach (var e in r.Entries)
                {
                    if (!e.IsFolder || e.IsLink || e.IsHiddenSystem) continue;
                    // (another folder under the same name: the scan's was renamed or deleted, so it is one of those read)
                    int child = tree.FindChild(at, e.Name);
                    if (child >= 0 && Enters(child)) pending.Push(child);
                    else if (!rules.Hides(here.PathOf(e.Name))) read.AddRange(ReadWhole(here.PathOf(e.Name), true, isProtected, ct, found));
                }
            }
            return tree.Version == version ? (same, read) : null;
        }

        // What a row is marked with as the scan has it: the same as Marks() makes of what the disk says.
        static FileFlags Marks(NodeFlags flags, string name, RenameFolder folder, bool checkNames, Func<string, string> protect, Func<string, string> protectDirectory)
        {
            bool directory = (flags & NodeFlags.Directory) != 0, link = (flags & (NodeFlags.Reparse | NodeFlags.Junction)) != 0, cloud = (flags & NodeFlags.Offline) != 0;
            var marks = directory ? FileFlags.Directory : FileFlags.None;
            bool blocked = (flags & NodeFlags.System) != 0;
            if (directory) blocked |= link || cloud || (protectDirectory ?? Safety.CannotRenameFolder)(folder.PathOf(name)) != null;
            else if (checkNames) blocked |= protect?.Invoke(folder.PathOf(name)) != null;
            if (blocked) marks |= FileFlags.Protected;
            if (cloud) marks |= FileFlags.CloudOnly;
            if (directory && link) marks |= FileFlags.Link;
            return marks;
        }

        // In a drive's own folder, and where Linux keeps its disks, single files are protected, not whole folders.
        static bool CheckNames(string folder, Func<string, string> protect)
        {
            if (folder.Length <= 3 || protect != null && Wsl.ContainsDisk(folder)) return true;
            return folder[0] == '\\' && System.IO.Path.GetPathRoot(folder) == folder;
        }

        static FileFlags Marks(FolderEntry e, RenameFolder folder, bool checkNames, Func<string, string> protect, Func<string, string> protectDirectory)
        {
            var marks = e.IsFolder ? FileFlags.Directory : FileFlags.None;
            bool blocked = (e.Attributes & Native.FILE_ATTRIBUTE_SYSTEM) != 0;
            if (e.IsFolder)
                blocked |= e.IsLink || e.IsCloudOnly ||
                    (protectDirectory ?? Safety.CannotRenameFolder)(folder.PathOf(e.Name)) != null;
            else if (checkNames) blocked |= protect?.Invoke(folder.PathOf(e.Name)) != null;
            if (blocked) marks |= FileFlags.Protected;
            if (e.IsCloudOnly) marks |= FileFlags.CloudOnly;
            if (e.IsFolder && e.IsLink) marks |= FileFlags.Link;
            return marks;
        }
    }
}
