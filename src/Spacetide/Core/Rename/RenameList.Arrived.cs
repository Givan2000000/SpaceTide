using System;
using System.Collections.Generic;
using System.Threading;

namespace Spacetide.Core.Rename
{
    // What came into the added folders since they were read. A folder is added for what is in it, so a refresh lists that too -
    // but not the names somebody took off the list.
    public sealed partial class RenameList
    {
        /// <summary>The names taken off the list while it had added folders, each after the folder it is in.</summary>
        string[] _leftOut = Array.Empty<string>();

        /// <summary>This list without names that somebody took off it, or that a run is done with: they stay off it.</summary>
        internal RenameList LeaveOut(ICollection<int> names, CancellationToken ct)
        {
            var list = Without(names, ct);
            if (Added.Length == 0 || names.Count == 0) return list;
            int at = _leftOut.Length;
            var leftOut = new string[at + names.Count * 2];
            Array.Copy(_leftOut, leftOut, at);
            foreach (int i in names)
            {
                leftOut[at++] = Folders[Folder[i]].Path;
                leftOut[at++] = Name[i];
            }
            list._leftOut = leftOut;
            return list;
        }

        /// <summary>
        /// The files and folders that the added folders bring in now and that are neither listed nor left out, by the folder
        /// they are in. The added folders are read again; of one that a scan of this program has (<paramref name="held"/>,
        /// one per added folder), only the folders in it that are not as the list has them.
        /// </summary>
        internal List<FolderPicks> Arrived((FileTree Tree, int Node)[] held, Func<string, string> protect, CancellationToken ct)
        {
            var added = new List<AddedFolder>(Added);
            var numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int k = 0; k < added.Count; k++) numbers[added[k].Path] = k + 1;
            var place = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int f = 0; f < Folders.Length; f++) place[Folders[f].Path] = f;
            var leftOut = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            for (int k = 0; k < _leftOut.Length; k += 2)
            {
                if (!leftOut.TryGetValue(_leftOut[k], out var names)) leftOut[_leftOut[k]] = names = new HashSet<string>(NameComparer.Instance);
                names.Add(_leftOut[k + 1]);
            }
            var (_, first, next) = IndexNames(ct);

            // Folders that are as their scan has them, where the scan has another number of items than the list: it was refreshed since.
            List<string> Differing(FileTree tree, List<int> same)
            {
                var paths = new List<string>();
                for (int k = 0; k < same.Count; k++)
                {
                    if ((k & 255) == 0) ImportPoint(ct);
                    string path = tree.GetPath(same[k]);
                    var (files, dirs) = Bringing(path, added, numbers);
                    if (files == 0 && dirs == 0) continue;
                    int more = 0;
                    foreach (int node in tree.Children(same[k]))
                        if (tree.IsAlive(node) && !tree.Has(node, NodeFlags.Virtual | NodeFlags.Metadata) && (tree.IsDir(node) ? dirs : files) > 0) more++;
                    if (place.TryGetValue(path, out int f))
                        for (int i = first[f]; i >= 0; i = next[i])
                            if ((Flags[i] & FileFlags.Gone) == 0 && (IsDirectory(i) ? dirs : files) > 0) more--;
                    if (leftOut.TryGetValue(path, out var names)) more -= names.Count;
                    if (more != 0) paths.Add(path);
                }
                return paths;
            }

            var reads = new Dictionary<string, FolderRead>(StringComparer.OrdinalIgnoreCase);
            for (int k = 0; k < Added.Length; k++)
            {
                if ((Added[k].Use & (FolderUse.Files | FolderUse.Folders)) == 0) continue;
                bool deep = (Added[k].Use & FolderUse.Deep) != 0;
                List<FolderRead> read;
                if (deep && held[k].Tree != null && ReadChanged(held[k].Tree, held[k].Node, protect, ct) is var (same, changed))
                {
                    read = changed;
                    read.AddRange(ReadBatch(Differing(held[k].Tree, same), protect, ct, null));
                }
                else read = ReadWhole(Added[k].Path, deep, protect, ct);
                foreach (var folder in read)
                    if (folder.Entries != null && !reads.ContainsKey(folder.Path)) reads.Add(folder.Path, folder);
            }

            var found = new List<FolderPicks>();
            var rules = IgnoredPaths.Current;
            foreach (var read in reads.Values)
            {
                ImportPoint(ct);
                var (files, dirs) = Bringing(read.Path, added, numbers);
                if (files == 0 && dirs == 0) continue;
                HashSet<string> listed = null;
                if (place.TryGetValue(read.Path, out int f))
                {
                    listed = new HashSet<string>(NameComparer.Instance);
                    for (int i = first[f]; i >= 0; i = next[i]) listed.Add(Name[i]);
                }
                leftOut.TryGetValue(read.Path, out var off);
                var here = new RenameFolder { Path = read.Path };
                var come = new List<int>();
                for (int k = 0; k < read.Entries.Count; k++)
                {
                    var entry = read.Entries[k];
                    if ((entry.IsFolder ? dirs : files) == 0 || listed?.Contains(entry.Name) == true || off?.Contains(entry.Name) == true) continue;
                    if (rules.Active && rules.Block(here.PathOf(entry.Name), entry.IsFolder) != null) continue;
                    come.Add(k);
                }
                if (come.Count > 0) found.Add(new FolderPicks { Read = read, Entries = come.ToArray() });
            }
            return found;
        }

        /// <summary>This list with what <see cref="Arrived"/> found, each name with the added folder that brings it in.</summary>
        internal RenameList WithArrived(List<FolderPicks> found, Func<string, string> protect, Func<string, string> protectDirectory, CancellationToken ct)
        {
            var list = AsAdded();
            int start = list.Count;
            return list.With(found, start, null, protect, protectDirectory, ct).AddedWithFolders(start, Array.Empty<AddedFolder>(), ct);
        }
    }
}
