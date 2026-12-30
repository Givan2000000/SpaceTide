using System;
using System.Collections.Generic;
using System.Linq;

namespace Spacetide.Core.Duplicates
{
    /// <summary>Which copy of a set stays: by a rule, or the ones marked by hand.</summary>
    internal enum KeepRule : byte { None, Newest, Oldest, ShortestPath, FastestDrive, Folder, Own }

    /// <summary>
    /// The marks on the copies of a finished search, and what taking the marked ones away gives back to each drive.  The sums
    /// follow the set that changed, so a click in a list of a hundred thousand copies costs one set.  What is counted is the
    /// room on the drive, not the length: the search leaves out files that are only in the cloud and lists a file with several
    /// names (hard links) once, so neither is promised here.
    /// </summary>
    internal sealed class CopyMarks
    {
        /// <summary>What the search found on one drive, all but the copy of each set that stays.</summary>
        internal sealed class Drive
        {
            internal string Root;
            internal int Copies, Marked;
            internal long Bytes, MarkedBytes;
            /// <summary>The faster drive has the lower number.</summary>
            internal int Rank = 2;
        }

        readonly FileTree _tree;
        readonly Drive[] _letters = new Drive[26];
        readonly Dictionary<string, Drive> _shares = new Dictionary<string, Drive>(StringComparer.OrdinalIgnoreCase);

        internal List<Drive> Drives { get; } = new List<Drive>();
        internal int Sets { get; private set; }
        internal int Files { get; private set; }
        internal int Copies { get; private set; }
        internal int Marked { get; private set; }
        internal int MarkedSets { get; private set; }
        internal long Bytes { get; private set; }
        internal long MarkedBytes { get; private set; }
        /// <summary>The extra copies by what kind of file they are.</summary>
        internal long[] Kinds { get; } = new long[(int)FileCategory.Folder + 1];

        internal CopyMarks(FileTree tree, List<DuplicateGroup> groups)
        {
            _tree = tree;
            foreach (var group in groups) Count(group, 1);
        }

        internal Drive DriveOf(string path)
        {
            int letter = path.Length > 2 && path[1] == ':' ? (path[0] | 32) - 'a' : -1;
            if (letter >= 0 && letter < 26) return _letters[letter] ??= Add(path.Substring(0, 3));
            string root = ShareOf(path);
            if (!_shares.TryGetValue(root, out var drive)) _shares[root] = drive = Add(root);
            return drive;
        }

        // "\\server\share\" of a network path (Path.GetPathRoot refuses a name that Linux wrote)
        static string ShareOf(string path)
        {
            int server = path.Length > 2 ? path.IndexOf('\\', 2) : -1, share = server < 0 ? -1 : path.IndexOf('\\', server + 1);
            return share < 0 ? path : path.Substring(0, share + 1);
        }

        Drive Add(string root)
        {
            var drive = new Drive { Root = root };
            Drives.Add(drive);
            return drive;
        }

        /// <summary>The room a copy takes on its drive.  One that is marked and has other names (hard links) gives none back: the file stays there.</summary>
        internal long OnDisk(DupFile file) =>
            _tree == null || file.Node < 0 || file.Node >= _tree.Count ? file.Size : file.Selected && _tree.Has(file.Node, NodeFlags.HardLink) ? 0 : _tree.Alloc[file.Node];

        /// <summary>What a set gives back: its marked copies, or all but one while none is marked.</summary>
        internal long Frees(DuplicateGroup group)
        {
            long writable = 0, marked = 0;
            bool any = false, readOnly = false;
            foreach (var file in group.Files)
            {
                if (file.ReadOnly) { readOnly = true; continue; }
                long bytes = OnDisk(file);
                writable += bytes;
                if (file.Selected) { any = true; marked += bytes; }
            }
            // Read-only files always stay, so no writable copy has to be held back in a mixed set.
            return any ? marked : readOnly ? writable : writable - OnDisk(group.Files[0]);
        }

        /// <summary>The first copy that is not marked stays; of a set with all of them marked the first one does.</summary>
        internal static DupFile Stays(DuplicateGroup group)
        {
            foreach (var file in group.Files) if (!file.Selected) return file;
            return group.Files[0];
        }

        internal FileCategory KindOf(DuplicateGroup group)
        {
            var file = group.Files[0];
            return _tree != null && file.Node >= 0 && file.Node < _tree.Count ? FileTypes.Of(_tree, file.Node) : FileTypes.OfPath(file.Path);
        }

        /// <summary>A set the search has just found.</summary>
        internal void Add(DuplicateGroup group) => Count(group, 1);

        void Count(DuplicateGroup group, int sign)
        {
            var stays = Stays(group);
            int marked = Marked;
            long before = Bytes;
            foreach (var file in group.Files)
            {
                if (file == stays) continue;
                long bytes = sign * OnDisk(file);
                var drive = DriveOf(file.Path);
                drive.Copies += sign;
                drive.Bytes += bytes;
                Copies += sign;
                Bytes += bytes;
                if (!file.Selected) continue;
                drive.Marked += sign;
                drive.MarkedBytes += bytes;
                Marked += sign;
                MarkedBytes += bytes;
            }
            Sets += sign;
            Files += sign * group.Files.Count;
            if (Marked != marked) MarkedSets += sign;
            Kinds[(int)KindOf(group)] += Bytes - before;
        }

        /// <summary>Changes a set and brings the sums up to date with it.</summary>
        internal void Change(DuplicateGroup group, Action change)
        {
            Count(group, -1);
            change();
            if (group.Files.Count > 1) Count(group, 1);
        }

        /// <summary>One copy marked or not, by hand.  The last copy that is not marked cannot be: one always stays.</summary>
        internal bool Mark(DuplicateGroup group, DupFile file, bool marked)
        {
            if (file.Selected == marked || marked && !CanMark(group, file)) return false;
            Change(group, () =>
            {
                file.Selected = marked;
                group.Kept = group.Files.Any(f => f.Selected) ? KeepRule.Own : KeepRule.None;
            });
            return true;
        }

        internal static bool CanMark(DuplicateGroup group, DupFile file) => !file.ReadOnly && (file.Selected || group.Files.Count(f => !f.Selected) > 1);

        /// <summary>Keeps this copy and marks the others, program files too: they were pointed at one by one.</summary>
        internal void KeepOnly(DuplicateGroup group, DupFile stays) => Change(group, () =>
        {
            bool any = false;
            foreach (var file in group.Files) any |= file.Selected = file != stays && !file.ReadOnly;
            group.Kept = any ? KeepRule.Own : KeepRule.None;
        });

        /// <summary>Marks the copies in folders that go and takes the mark off those in the folder that stays for them.  Program
        /// files are not marked.  True when a mark changed.</summary>
        /// <param name="kept">A folder of the scan, and the one that stays of those that are like it: itself, or another.</param>
        /// <param name="marked">Goes up by the copies that are marked in the folders that go.</param>
        /// <param name="links">Where a copy has further names: one of them in the folder that stays is enough.</param>
        internal bool KeepFolders(DuplicateGroup group, IReadOnlyDictionary<int, int> kept, ref int marked, LinkedNames links = null)
        {
            int In(int file)
            {
                for (int up = _tree.Parent[file]; up >= 0; up = _tree.Parent[up])
                {
                    if (kept.ContainsKey(up)) return up;
                    if (up == _tree.Root) break;
                }
                return -1;
            }
            var folders = group.Files.Select(file => In(file.Node)).ToArray();
            var named = links == null ? new int[0] : group.Files.SelectMany(file => links.Others(file.Node)).Select(In).ToArray();
            var goes = Array.ConvertAll(folders, folder => folder >= 0 && kept[folder] != folder && (Array.IndexOf(folders, kept[folder]) >= 0 || Array.IndexOf(named, kept[folder]) >= 0));
            var stay = new HashSet<int>(folders.Where((folder, i) => goes[i]).Select(folder => kept[folder]));
            bool changed = false;
            // (first what stays: the last copy without a mark cannot get one)
            for (int i = 0; i < folders.Length; i++)
                if (stay.Contains(folders[i]) && !goes[i]) changed |= Mark(group, group.Files[i], false);
            for (int i = 0; i < folders.Length; i++)
            {
                if (!goes[i]) continue;
                if (!group.Files[i].ProgramFile) changed |= Mark(group, group.Files[i], true);
                if (group.Files[i].Selected) marked++;
            }
            return changed;
        }

        /// <summary>One copy always stays.  Samples can take two sets for one: marked against a copy that turned out to be in the
        /// other set, all copies of this one would be marked.</summary>
        internal void LeaveOne(DuplicateGroup group)
        {
            if (group.Files.TrueForAll(file => file.Selected)) Change(group, () => group.Files[0].Selected = false);
        }

        internal void Clear(DuplicateGroup group)
        {
            if (group.Kept == KeepRule.None) return;
            Change(group, () =>
            {
                foreach (var file in group.Files) file.Selected = false;
                group.Kept = KeepRule.None;
            });
        }

        /// <summary>
        /// Marks the copies a rule does not keep.  Program files are never marked by a rule: an app may need a file at each of
        /// its places.  False when the rule says nothing about this set (no copy in the folder that was chosen).
        /// </summary>
        internal bool Apply(DuplicateGroup group, KeepRule rule, string folder = null)
        {
            return Apply(group, rule, folder, out _);
        }

        internal bool Apply(DuplicateGroup group, KeepRule rule, string folder, out DupFile kept)
        {
            var stays = kept = Choose(group.Files, rule, folder);
            if (stays == null) return false;
            Change(group, () =>
            {
                bool any = false;
                foreach (var file in group.Files) any |= file.Selected = file != stays && !file.ProgramFile && !file.ReadOnly;
                group.Kept = any ? rule : KeepRule.None;
            });
            return true;
        }

        // Copies often have the same date to the second: the shortest path decides then, not the order they were found in.
        DupFile Choose(List<DupFile> files, KeepRule rule, string folder) => (rule switch
        {
            KeepRule.Newest => files.OrderByDescending(f => f.Modified),
            KeepRule.Oldest => files.OrderBy(f => f.Modified),
            KeepRule.ShortestPath => files.OrderBy(f => f.Path.Length),
            KeepRule.FastestDrive => files.OrderBy(f => DriveOf(f.Path).Rank).ThenByDescending(f => f.Modified),
            KeepRule.Folder => files.Where(f => ScanSet.Contains(folder, f.Path)).OrderByDescending(f => f.Modified),
            _ => null,
        })?.ThenBy(f => f.Path.Length).ThenBy(f => f.Path).FirstOrDefault();

        /// <summary>How fast a drive is: what has no moving parts first, a hard disk after it, the network last.</summary>
        internal static int RankOf(VolumeInfo volume) =>
            volume.Kind == DriveKind.Network ? 3 : volume.SeekPenalty == false ? volume.BusType == "NVMe" ? 0 : 1 : 2;
    }
}
