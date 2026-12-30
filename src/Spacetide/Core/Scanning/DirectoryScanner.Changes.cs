using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Spacetide.Core.Scanning
{
    public sealed unsafe partial class DirectoryScanner
    {
        // A file tool knows where it wrote. List those directories once, retaining the other
        // branches of the snapshot. Never advance the journal cursor on the strength of these hints.
        internal static FileTree RefreshChanges(FileTree old, ScanOptions o, ScanProgress progress, CancellationToken stop)
        {
            // A caller tracking live folders needs independent, publishable parts and can
            // keep completed ones on Stop. Leave that work to the live scan pipeline.
            if (progress.Live?.TrackFolders == true) return null;
            if (old.LiveSession != null || old.FactsByDrive == null || old.StoppedParts != null ||
                old.MissingParts.Length != 0 || old.Metric != o.Metric || old.RecentDays != o.RecentDays ||
                !string.Equals(old.Target, ScanSet.Canonical(o.Path), StringComparison.OrdinalIgnoreCase)) return null;

            var clock = Stopwatch.StartNew();
            int version = old.Version;
            var work = new List<FolderUpdate>();
            var kept = new List<string>();
            var roots = old.Parts ?? new[] { old.Target };
            foreach (string root in roots)
            {
                stop.ThrowIfCancellationRequested();
                var paths = o.ChangedPaths.Where(p => ScanSet.Contains(root, p) || ScanSet.Contains(p, root)).ToList();
                if (paths.Count == 0) { kept.Add(root); continue; }
                string drive = ScanEngine.VolumeKey(root);
                if (!old.FactsByDrive.TryGetValue(drive, out var facts) || facts.External) return null;
                var update = new FolderUpdate(root, drive, old.FindByPath(root));
                if (update.Node < 0 || !update.Plan(old, paths, o.Listings?.Recursive, facts)) return null;
                work.Add(update);
            }
            if (work.Count == 0) return null;
            // A drive can have several separately selected folders. If one of its other roots
            // was replaced, use the normal selection check so that it is read afresh as well.
            foreach (string path in kept)
                foreach (var update in work)
                    if (ScanSet.Contains(update.Drive, path) && old.FactsByDrive[update.Drive].Folders?.TryGetValue(path, out var folder) == true)
                    {
                        using var current = new ScanSource(path);
                        if (!current.Present || current.Identity != folder.Identity) return null;
                        break;
                    }

            progress.ReadingTarget = string.Join("|", work.SelectMany(w => w.Folders.Values).Take(32));
            progress.Phase = "Listing changed folders";
            if (Elevation.IsAdministrator) Elevation.TryEnablePrivilege("SeBackupPrivilege");
            // Stage the changes off the UI thread. Readers continue to see the old tree until
            // every location succeeds. Node numbers outside the edits stay stable.
            progress.WaitWhilePaused(stop);
            stop.ThrowIfCancellationRequested();
            using var b = new FileTree.FolderEdits(old);
            foreach (var update in work)
            {
                stop.ThrowIfCancellationRequested();
                if (old.Version != version) throw new OperationCanceledException(stop);
                update.Read(old, b, progress, stop, o.Listings);
            }
            stop.ThrowIfCancellationRequested();
            progress.Phase = "Building tree";
            var tree = b.Apply(stop);
            stop.ThrowIfCancellationRequested();
            if (old.Version != version) throw new OperationCanceledException(stop);
            if (tree.OrphanCount > old.OrphanCount) throw new ScanException("The refreshed scan failed its consistency check.");
            tree.Parts = old.Parts;
            tree.RequestedPath = old.RequestedPath;
            tree.VolumeRoot = old.VolumeRoot;
            tree.FileSystem = old.FileSystem;
            tree.ScanMethod = old.ScanMethod;
            tree.ScanThreads = old.ScanThreads;
            tree.FastScanFailed = old.FastScanFailed;
            tree.WhyStandard = old.WhyStandard;
            tree.FullScanAt = old.FullScanAt;
            tree.RefreshCount = old.RefreshCount + 1;
            tree.FactsByDrive = new Dictionary<string, FileTree.DriveFacts>(old.FactsByDrive, StringComparer.OrdinalIgnoreCase);
            tree.DriveTimes = old.DriveTimes;
            if (old.DriveSpace != null) tree.DriveSpace = new Dictionary<int, (long, long)>(old.DriveSpace);
            if (old.PartUsedBytes != null) tree.PartUsedBytes = new Dictionary<string, long>(old.PartUsedBytes, StringComparer.OrdinalIgnoreCase);
            // The next check of a drive starts from its tree as before. Only a folder asked for in full can hold
            // what Windows recorded nothing about, and that check would not find it.
            if (!old.IsSet && o.Rescan == null)
                (tree.RefreshStartFile, tree.RefreshStart) = old.HasPlaceInJournal ? (null, old) : (old.RefreshStartFile, old.RefreshStart);
            if (old.RefreshDrives != null)
                foreach (string drive in old.RefreshDrives.Keys)
                    if (o.Rescan == null || !work.Any(update => string.Equals(update.Drive, drive, StringComparison.OrdinalIgnoreCase)))
                        tree.KeepDrive(old, drive);
            foreach (var update in work) update.Finish(tree);
            tree.RefreshFolders = work.Sum(w => w.Folders.Count);
            tree.RefreshNote = $"Listed {tree.RefreshFolders:N0} changed folders and included new subfolders.";
            tree.Notes.Add(tree.RefreshNote);
            if (kept.Count != 0) tree.Notes.Add("Kept as they were, as SpaceTide changed nothing on them: " + string.Join(", ", kept));
            tree.Elapsed = clock.Elapsed;
            tree.LastRefreshElapsed = tree.Elapsed;
            progress.Phase = "Done";
            return tree;
        }

        // Held scans are updated in sequence after the visible one. Retain small listings
        // just for this batch, keyed by the directory identity including the last write.
        internal sealed class FolderListings
        {
            internal readonly string[] Recursive;
            readonly Dictionary<(uint, ulong, long, long), FileTree> _listed = new Dictionary<(uint, ulong, long, long), FileTree>();
            int _entries;

            internal FolderListings(string[] recursive) => Recursive = recursive;

            internal FileTree Get(ScanSource source) => _listed.TryGetValue(source.Identity, out var tree) ? tree : null;

            internal void Keep(ScanSource source, FileTree tree)
            {
                if (_listed.Count >= 128 || tree.Count > 65536 - _entries) return;
                _listed[source.Identity] = tree;
                _entries += tree.Count;
            }
        }

        sealed class FolderUpdate
        {
            internal readonly string Path, Drive;
            internal readonly int Node;
            internal readonly Dictionary<int, string> Folders = new Dictionary<int, string>();
            readonly HashSet<int> _recursive = new HashSet<int>();
            readonly List<int> _new = new List<int>();
            (uint Serial, ulong File, long Created, long Written) _identity;

            internal FolderUpdate(string path, string drive, int node) => (Path, Drive, Node) = (path, drive, node);

            internal bool Plan(FileTree old, List<string> paths, string[] recursive, FileTree.DriveFacts facts)
            {
                using var root = new ScanSource(Path);
                _identity = root.Identity;
                if (!root.Present || _identity.Serial == 0 || facts.Serial != _identity.Serial) return false;
                if (facts.Folders?.TryGetValue(Path, out var prior) == true &&
                    (prior.Identity.File != _identity.File || prior.Identity.Created != _identity.Created)) return false;
                foreach (string change in paths)
                {
                    // For a missing or newly created path start at the nearest surviving ancestor
                    // shared by both versions. One listing handles all names in the same folder.
                    string path = ScanSet.Contains(change, Path) ? Path : change;
                    while (path != null && ScanSet.Contains(Path, path))
                    {
                        int id = old.FindByPath(path);
                        if (id >= 0 && old.IsDir(id) && old.IsAlive(id))
                        {
                            if (Folders.ContainsKey(id)) break;
                            if (old.Has(id, NodeFlags.Junction | NodeFlags.Virtual)) return false;
                            if (Directory.Exists(path))
                            {
                                Folders.Add(id, path);
                                if (recursive != null && recursive.Any(p => ScanSet.Contains(p, path))) _recursive.Add(id);
                                break;
                            }
                        }
                        path = FileTree.Above(path);
                    }
                    if (path == null) return false;
                }
                return Folders.Count != 0;
            }

            internal void Read(FileTree old, FileTree.FolderEdits b, ScanProgress progress, CancellationToken stop, FolderListings listings)
            {
#if TESTS
                bool started = false;
#endif
                using var source = new ScanSource(Path);
                if (!source.Present || source.Identity != _identity) throw ScanUnavailableException.ForPath(Path);
                foreach (var entry in Folders.OrderBy(pair => pair.Value.Length))
                {
                    int dir = entry.Key;
                    if (b.Replaced(dir)) continue;
                    progress.WaitWhilePaused(stop);
                    stop.ThrowIfCancellationRequested();
                    progress.CurrentPath = entry.Value;
                    using var at = new ScanSource(entry.Value);
                    if (!at.Present || at.Identity.Serial != _identity.Serial ||
                        (File.GetAttributes(entry.Value) & FileAttributes.ReparsePoint) != 0)
                        throw ScanUnavailableException.ForPath(entry.Value);
                    var listed = listings?.Get(at);
#if TESTS
                    if (!started && (listed == null || _recursive.Contains(dir)))
                    {
                        ScanEngine.StartedForTests?.Invoke(Path);
                        started = true;
                    }
#endif
                    if (_recursive.Contains(dir))
                    {
                        foreach (int child in old.Children(dir)) b.Removed.Add(child);
                        _new.Add(b.Anchor(dir, entry.Value, Path));
                        continue;
                    }
                    if (listed == null)
                    {
                        listed = BrowseOne(entry.Value, stop, trackIds: true);
                        at.Verify();
                        if (listed.Has(listed.Root, NodeFlags.Denied))
                            throw new ScanException(string.Format(ScanException.NotOpened, entry.Value));
                        listings?.Keep(at, listed);
                        progress.Files += listed.Files[listed.Root];
                        progress.Dirs++;
                    }
                    Merge(old, b, dir, listed, stop);
                }
                if (_new.Count != 0)
                {
                    // Only new or explicitly rewritten trees need descent. The ordinary scanner
                    // handles wide folders, junctions, cancellation and pausing here too.
                    var scanner = new DirectoryScanner(b.Added, progress, stop, 256 * 1024) { _root = 0, _rootPath = Path };
                    foreach (int id in _new) scanner._stack.Push(new Work { Id = id });
                    int threads = VolumeInfo.ForPath(Path).RecommendedThreads;
                    RunWorkers(scanner, _recursive.Count != 0 ? threads : Math.Min(_new.Count, threads), progress, null, stop);
                    stop.ThrowIfCancellationRequested();
                    if (scanner._sourceLost) throw ScanUnavailableException.ForPath(Path);
                }
                source.Verify();
                _identity = source.Identity;
            }

            void Merge(FileTree old, FileTree.FolderEdits b, int dir, FileTree listed, CancellationToken stop)
            {
                var prior = new Dictionary<string, int>(old.ChildCount[dir], StringComparer.Ordinal);
                foreach (int id in old.Children(dir))
                    if (!old.Has(id, NodeFlags.Metadata | NodeFlags.Virtual)) prior[old.GetName(id)] = id;
                b.Listed[dir] = listed.Modified[listed.Root];
                int anchor = -1;
                foreach (int child in listed.Children(listed.Root))
                {
                    stop.ThrowIfCancellationRequested();
                    string name = listed.GetName(child);
                    bool folder = listed.IsDir(child);
                    var flags = listed.Flags[child];
                    int id;
                    if (prior.TryGetValue(name, out id))
                    {
                        prior.Remove(name);
                        bool sameKind = old.IsDir(id) == folder && old.Has(id, NodeFlags.Junction) == listed.Has(child, NodeFlags.Junction);
                        if (!sameKind || folder && old.FileId != null && old.FileId[id] != listed.FileId[child])
                        {
                            b.Removed.Add(id);
                            id = -1;
                        }
                        else if (folder) continue;
                        else if (old.Has(id, NodeFlags.LinkDuplicate | NodeFlags.HardLink))
                            flags |= old.Flags[id] & (NodeFlags.LinkDuplicate | NodeFlags.HardLink);
                    }
                    else id = -1;
                    if (id < 0)
                    {
                        if (anchor < 0) anchor = b.Anchor(dir, Folders[dir], Path);
                        int added = b.Added.AddNode(anchor, name, flags);
                        if (folder && (flags & NodeFlags.Junction) == 0) _new.Add(added);
                        b.Added.Modified[added] = listed.Modified[child];
                        b.Added.Size[added] = listed.Size[child];
                        b.Added.Alloc[added] = listed.Alloc[child];
                        if (b.Added.FileId != null) b.Added.FileId[added] = listed.FileId[child];
                    }
                    else b.Compare(id, listed, child, flags);
                }
                foreach (int id in prior.Values) b.Removed.Add(id);
            }

            internal void Finish(FileTree tree)
            {
                var facts = tree.FactsByDrive[Drive];
                tree.FactsByDrive[Drive] = facts.AfterChange(Path, _identity);
                if (!Native.GetDiskFreeSpaceExW(Path, out _, out ulong total, out ulong free)) return;
                if (tree.IsSet)
                {
                    if (tree.DriveSpace?.ContainsKey(Node) == true) tree.DriveSpace[Node] = ((long)total, (long)free);
                    if (tree.PartUsedBytes != null) tree.PartUsedBytes[Path] = (long)total - (long)free;
                }
                else (tree.VolumeTotalBytes, tree.VolumeFreeBytes) = ((long)total, (long)free);
            }
        }
    }
}
