using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Spacetide.Core.Rename
{
    public sealed partial class RenameList
    {
        void RebaseFolders(RenamePlan done, RenameList list)
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Count; i++)
                if (IsDirectory(i) && done.State[i] == FileState.Renamed)
                    names[PathOf(i)] = done.NewName[i];
            if (names.Count > 0)
                (list.Folders, list._leftOut) = RebaseFolders((path, parent) => names.TryGetValue(path, out string name) ? name : null);
        }

        /// <summary>
        /// This list after an undo, made here or anywhere else (Settings): the items it gave their names back carry them
        /// again, and the items in folders it gave their names back are found under those folders again - from the paths
        /// the undo gives, so nothing is looked for on the disk. (Items it put in another folder are left to the next
        /// read of the disk.) The list itself when the undo touched none of it.
        /// </summary>
        /// <param name="back">Each item put back: the path it had, to the path it is back at.</param>
        public RenameList Restored(IReadOnlyDictionary<string, string> back)
        {
            var byFolder = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            string last = null;
            int lastCut = -1;
            Dictionary<string, string> names = null;
            foreach (var item in back)
            {
                if (item.Value == null) continue;
                // The usual undo changes only the last component of an ordinary
                // path. As in Plus, leave every other spelling to System.IO.Path.
                string folder, from, to;
                int cut = item.Key.LastIndexOf('\\');
                bool same = cut >= 2 && cut == lastCut && string.CompareOrdinal(item.Key, 0, last, 0, cut) == 0;
                if (cut >= 2 && cut == item.Value.LastIndexOf('\\') && string.CompareOrdinal(item.Key, 0, item.Value, 0, cut) == 0 &&
                    (same ? PlainName(item.Key, cut + 1) : PlainPath(item.Key)) && PlainName(item.Value, cut + 1))
                {
                    folder = same ? last : item.Key.Substring(0, cut == 2 ? 3 : cut);
                    lastCut = cut;
                    from = item.Key.Substring(cut + 1);
                    to = item.Value.Substring(cut + 1);
                }
                else
                {
                    lastCut = -1;
                    folder = Path.GetDirectoryName(item.Key);
                    if (folder == null || !string.Equals(folder, Path.GetDirectoryName(item.Value), StringComparison.OrdinalIgnoreCase)) continue;
                    from = Path.GetFileName(item.Key);
                    to = Path.GetFileName(item.Value);
                }
                if (!ReferenceEquals(folder, last))
                {
                    if (!byFolder.TryGetValue(folder, out names))
                        byFolder[folder] = names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    last = folder;
                }
                names[from] = to;
            }
            if (byFolder.Count == 0) return this;
            // by folder first: the name of each item is looked up only in the folders the undo changed
            var inFolder = new Dictionary<string, string>[Folders.Length];
            for (int f = 0; f < Folders.Length; f++)
                byFolder.TryGetValue(Folders[f].Path, out inFolder[f]);
            // Look up parent folders in the same table. A second dictionary of
            // every full path would mostly hold files that have no descendants.
            var (folders, leftOut) = RebaseFolders((path, parent) =>
                byFolder.TryGetValue(Path.GetDirectoryName(path), out var table) && table.TryGetValue(Path.GetFileName(path), out string name) ? name : null);
            RenameList Copy()
            {
                var result = Sized(Count);
                (result.Folders, result._leftOut) = (folders, leftOut);
                CopyRowsTo(result, Own, CancellationToken.None);
                return result;
            }
            // A folder may no longer have a single listed row. Its removed
            // names still have to follow Undo or Refresh will add them again.
            bool changed = !ReferenceEquals(folders, Folders);
            for (int k = 0; k < leftOut.Length; k += 2)
            {
                if (byFolder.TryGetValue(_leftOut[k], out var table) && table.TryGetValue(_leftOut[k + 1], out string old))
                    leftOut[k + 1] = old;
                changed |= leftOut[k] != _leftOut[k] || leftOut[k + 1] != _leftOut[k + 1];
            }
            var list = changed ? Copy() : null;
            for (int i = 0; i < Count; i++)
            {
                if (inFolder[Folder[i]] is Dictionary<string, string> here && here.TryGetValue(Name[i], out string name))
                {
                    list ??= Copy();
                    list.Name[i] = name;
                    list.Before[i] = null;
                }
            }
            if (list == null) return this;
            list.FollowNames(this);
            return list;
        }

        /// <summary>The folders' paths, and those of the names left out, with these folders renamed (each by its path: its new name).</summary>
        (RenameFolder[], string[]) RebaseFolders(Func<string, string, string> newName)
        {
            var paths = new FolderPaths(newName);
            var result = new RenameFolder[Folders.Length];
            bool moved = false;
            for (int i = 0; i < result.Length; i++)
            {
                var folder = Folders[i];
                string actual = paths.Resolve(folder.Path);
                moved |= actual != folder.Path;
                result[i] = actual == folder.Path ? folder : folder.With(actual, folder.Others);
            }
            var leftOut = (string[])_leftOut.Clone();
            for (int i = 0; i < leftOut.Length; i += 2) leftOut[i] = paths.Resolve(leftOut[i]);
            return (moved ? result : Folders, leftOut);
        }

        internal RenameList Refresh(Func<string, string> protect, Func<string, string> protectDirectory, CancellationToken ct,
            ImportProgress progress)
        {
            var reads = ReadCurrent(protect, ct, progress);
            // Verification changes rows in place. Only the new preview owns these arrays, even if the refresh stops.
            ImportPoint(ct);
            var list = Sized(Count);
            list.Folders = Folders;
            CopyRowsTo(list, Own, ct);
            list = list.ReadFolders(reads, false, protect, int.MaxValue, protectDirectory, reuseArrays: true, ct: ct, progress: progress);
            if (!ReferenceEquals(list.Folders, Folders)) list.FollowNames(this);
            return list;
        }

        /// <summary>Refreshes paths after Undo, including when only part of a directory rename was undone.</summary>
        internal List<FolderRead> ReadCurrent(Func<string, string> protect, CancellationToken ct, ImportProgress progress = null)
        {
            if (progress != null) Volatile.Write(ref progress.FoldersTotal, Folders.Length);
            Dictionary<string, int> moved = null;
            for (int i = 0; i < Count; i++)
            {
                if ((i & 4095) == 0) ImportPoint(ct);
                if (Before[i] != null && IsDirectory(i))
                    (moved ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase))[PathOf(i)] = i;
            }
            if (moved == null)
            {
                var folders = new string[Folders.Length];
                for (int f = 0; f < Folders.Length; f++)
                {
                    if ((f & 4095) == 0) ImportPoint(ct);
                    folders[f] = Folders[f].Path;
                }
                return ReadBatch(folders, protect, ct, progress);
            }

            var listed = new Dictionary<string, List<FolderEntry>>(StringComparer.OrdinalIgnoreCase);
            List<FolderEntry> Entries(string path)
            {
                ImportPoint(ct);
                if (!listed.TryGetValue(path, out var entries)) listed[path] = entries = FolderListing.List(path, IntPtr.Zero, ct);
                return entries;
            }
            var paths = new FolderPaths((path, parent) =>
            {
                if (!moved.TryGetValue(path, out int i) || Entries(parent) is not List<FolderEntry> entries) return null;
                for (int k = 0; k < entries.Count; k++)
                {
                    if ((k & 4095) == 0) ImportPoint(ct);
                    var entry = entries[k];
                    if (entry.IsFolder && !entry.IsLink &&
                        (FileId[i] != 0 ? FileId[i] == entry.FileId : Created[i] != 0 && Created[i] == entry.Created) &&
                        (NameComparer.Instance.Equals(entry.Name, Name[i]) || NameComparer.Instance.Equals(entry.Name, Before[i])))
                        return entry.Name;
                }
                return null;
            });
            var reads = new List<FolderRead>(Folders.Length);
            foreach (var folder in Folders)
            {
                ImportPoint(ct);
                string path = paths.Resolve(folder.Path);
                reads.Add(new FolderRead { Path = path, PreviousPath = folder.Path, Entries = Entries(path),
                    Why = protect?.Invoke(new RenameFolder { Path = path }.PathOf("x")) });
                if (progress != null) Volatile.Write(ref progress.FoldersRead, reads.Count);
            }
            return reads;
        }

        sealed class FolderPaths
        {
            readonly Func<string, string, string> _newName;
            readonly Dictionary<string, string> _paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            readonly Stack<string> _pending = new Stack<string>();

            internal FolderPaths(Func<string, string, string> newName) { _newName = newName; }

            internal string Resolve(string path)
            {
                string at = path, parent;
                while (!_paths.TryGetValue(at, out parent))
                {
                    string next = Path.GetDirectoryName(at);
                    if (string.IsNullOrEmpty(next)) { parent = at; break; }
                    _pending.Push(at);
                    at = next;
                }
                while (_pending.Count != 0)
                {
                    at = _pending.Pop();
                    string name = _newName(at, parent) ?? Path.GetFileName(at);
                    parent = _paths[at] = parent.EndsWith("\\", StringComparison.Ordinal) ? parent + name : parent + "\\" + name;
                }
                return parent;
            }
        }
    }
}
