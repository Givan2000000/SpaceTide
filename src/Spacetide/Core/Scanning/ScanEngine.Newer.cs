using System;
using System.Collections.Generic;
using System.Linq;

namespace Spacetide.Core.Scanning
{
    // A scan brought up to newer ones that were made and saved while something else was on screen, as the schedule makes them:
    // a drive among those of a set, or the drive around a folder.  No drive is read for it.
    public static partial class ScanEngine
    {
        /// <summary>The same location as the newest saved scans know it.  Null: none of them is newer, or the scan changed meanwhile.</summary>
        internal static FileTree FromNewerScans(FileTree tree)
        {
            var source = tree.FullIndex;
            int version = source.Version;
            if (source.LiveSession != null || source.StoppedParts != null || source.Edits.Length > 0) return null;
            var saved = ScanCache.List(removeObsolete: false).Where(info => !string.Equals(info.Target, source.Target, StringComparison.OrdinalIgnoreCase)).ToList();
            var opened = new Dictionary<string, FileTree>(StringComparer.OrdinalIgnoreCase);
            var newer = new Dictionary<string, (FileTree Tree, int Node)>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in source.Parts ?? new[] { source.Target })
            {
                var known = source.HistoryTime(part);
                foreach (var info in saved.Where(info => info.ScannedAt > known && ScanSet.Parts(info.Target).Any(place => ScanSet.Contains(place, part))))
                {
                    if (!opened.TryGetValue(info.Target, out var scan))
                        opened[info.Target] = scan = ScanCache.LoadComplete(info.Target, source.Metric, source.RecentDays)?.FullIndex;
                    int node = scan?.FindByPath(part) ?? -1;
                    if (node < 0 || !scan.IsDir(node) || scan.Has(node, NodeFlags.Denied) || scan.HistoryTime(part) <= known) continue;
                    newer[part] = (scan, node);
                    break;
                }
            }
            if (newer.Count == 0) return null;
            FileTree whole;
            try { whole = source.IsSet ? WithNewer(source, newer) : Alone(source, newer[source.Target]); }
            catch (FileTree.ChangedException) { return null; }
            if (whole == null || source.Version != version) return null;
            whole.RecordedAt = whole.ScannedAt;   // (what is put in is in the history)
            whole.FromCache = true;
            whole.Notes.Add("Taken from newer saved scans: " + string.Join(", ", newer.Keys));
            return IgnoredPaths.Current.Apply(whole);
        }

        static FileTree Alone(FileTree source, (FileTree Tree, int Node) newer)
        {
            var (scan, node) = newer;
            var one = FileTree.FolderFromScan(scan, node, source.RootPath);
            one.ScannedAt = scan.HistoryTime(source.Target);
            (one.VolumeRoot, one.FileSystem) = (source.VolumeRoot, source.FileSystem);
            if (!scan.IsSet) return one;
            var space = scan.DriveSpace == null ? default : scan.DriveSpace.Where(drive => ScanSet.Contains(scan.GetPath(drive.Key), source.Target)).Select(drive => drive.Value).FirstOrDefault();
            (one.VolumeTotalBytes, one.VolumeFreeBytes) = space.Total > 0 ? space : (source.VolumeTotalBytes, source.VolumeFreeBytes);
            return one;
        }

        /// <summary>A set with newer scans in the place of what it had of some of its drives and folders.</summary>
        static FileTree WithNewer(FileTree set, Dictionary<string, (FileTree Tree, int Node)> newer)
        {
            var parts = set.Parts.Where(path => !set.MissingParts.Contains(path, StringComparer.OrdinalIgnoreCase))
                .Select(path => newer.TryGetValue(path, out var found) ? (found.Tree, found.Node, Path: path) : (Tree: set, Node: set.FindByPath(path), Path: path)).ToList();
            if (parts.Any(part => part.Node < 0)) return null;
            var whole = FileTree.Combine(parts, set.Target, set.Metric, set.RecentDays);
            (whole.ScanMethod, whole.FileSystem, whole.ScanThreads) = (set.ScanMethod, set.FileSystem, set.ScanThreads);
            // (a set saved by an older version does not say what each of its drives brought)
            if (set.FactsByDrive != null)
            {
                var facts = new Dictionary<string, FileTree.DriveFacts>(set.FactsByDrive, StringComparer.OrdinalIgnoreCase);
                foreach (var part in parts.Where(part => !ReferenceEquals(part.Tree, set) && ScanSet.IsDriveRoot(part.Path)))
                {
                    string drive = VolumeKey(part.Path);
                    FileTree.DriveFacts brought = null;
                    if (!part.Tree.IsSet) brought = FileTree.DriveFacts.Of(new List<FileTree> { part.Tree }, part.Tree.Elapsed, part.Tree.FastScanFailed);
                    else part.Tree.FactsByDrive?.TryGetValue(drive, out brought);
                    if (brought == null || !facts.TryGetValue(drive, out var before)) continue;
                    if (!part.Tree.IsSet) (brought.Serial, brought.External, brought.Identity) = (before.Serial, before.External, before.Identity);
                    facts[drive] = brought;
                }
                AddFigures(whole, facts);
            }
            AddSpace(whole, parts);
            if (set.RefreshDrives != null)
            {
                // (an index from before the newer scan has nothing to offer that this one lacks)
                foreach (string drive in set.RefreshDrives.Keys)
                    if (!newer.Keys.Any(path => ScanSet.Contains(drive, path))) whole.KeepDrive(set, drive);
                whole.RefreshDrivesVersion = whole.Version;
            }
            whole.MissingParts = set.MissingParts;
            (whole.Elapsed, whole.DriveTimes, whole.FullScanAt) = (set.Elapsed, set.DriveTimes, set.FullScanAt);
            whole.PartTimes = parts.ToDictionary(part => part.Path, part => part.Tree.HistoryTime(part.Path), StringComparer.OrdinalIgnoreCase);
            whole.ScannedAt = whole.PartTimes.Values.Max();
            return whole;
        }
    }
}
