using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    /// <summary>
    /// --verify-set-refresh: what a file tool does to a scan of several drives. A set of a scratch folder on each of two
    /// drives is scanned; a file on the first is deleted and taken off the scan in place, as the Delete page does; and the
    /// set is checked again with that file named as the change. The second drive must keep its part as it was, not read
    /// again (a file put there without telling must not show), and once that file is gone again the result must equal a
    /// full scan of the set, entry by entry, with the same figures.
    /// </summary>
    static class SetRefreshCheck
    {
        static FileTree Scan(string target, FileTree previous = null, string[] changed = null) =>
            ScanEngine.Scan(new ScanOptions { Path = target, PreviousSet = previous, ChangedPaths = changed }, new ScanProgress(), CancellationToken.None);

        public static bool Run(StringBuilder sb, string firstParent, string secondParent)
        {
            string name = "set-refresh-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string first = Path.Combine(Path.GetFullPath(firstParent), name), second = Path.Combine(Path.GetFullPath(secondParent), name);
            bool ok = true;
            void Check(bool pass, string what)
            {
                sb.AppendLine((pass ? "PASS  " : "FAIL  ") + what);
                ok &= pass;
            }
            try
            {
                foreach (string root in new[] { first, second })
                    for (int d = 0; d < 10; d++)
                    {
                        string folder = Directory.CreateDirectory(Path.Combine(root, "folder " + d)).FullName;
                        for (int f = 0; f < 20; f++) File.WriteAllBytes(Path.Combine(folder, $"file {f}.bin"), new byte[1000 + 37 * f]);
                    }
                string target = ScanSet.Canonical(new[] { first, second });
                var before = Scan(target);
                Check(before.FactsByDrive?.Count == 2, $"the set is read from two drives ({before.FactsByDrive?.Count ?? 0})");
                if (before.FactsByDrive?.Count != 2) return false;

                // the Delete page: the file goes, and leaves the scan on screen at once
                string gone = Path.Combine(first, "folder 3", "file 7.bin");
                File.Delete(gone);
                before.RemoveMany(new[] { before.FindByPath(gone) });
                var sw = Stopwatch.StartNew();
                var after = Scan(target, before, new[] { gone });
                sw.Stop();
                sb.AppendLine($"Checked again after the change in {sw.ElapsedMilliseconds:N0} ms (the first scan took {before.Elapsed.TotalMilliseconds:N0} ms)");
                Check(after.FindByPath(gone) < 0, "the deleted file is not in the checked scan");
                Check(after.Notes.Any(n => n.StartsWith("Kept as they were", StringComparison.Ordinal)), "the scan notes the drive it kept");
                var full = Scan(target);
                Check(RefreshCheck.Compare(sb, after, full, excuseLaterChanges: false), "the checked scan equals a full scan of the set, entry by entry");
                Check(after.Size[after.Root] == full.Size[full.Root] && after.Alloc[after.Root] == full.Alloc[full.Root] &&
                      after.Files[after.Root] == full.Files[full.Root] && after.Dirs[after.Root] == full.Dirs[full.Root],
                      $"with the same totals ({after.Files[after.Root]:N0} files, {Format.Bytes(after.Size[after.Root])})");
                Check(after.ScanMethod == full.ScanMethod && after.FileSystem == full.FileSystem && after.DeniedCount == full.DeniedCount &&
                      after.HardLinkCount == full.HardLinkCount && after.DriveTimes.Length == full.DriveTimes.Length,
                      $"and the same figures ({after.ScanMethod}; {after.FileSystem}; {after.DeniedCount} not readable)");
                Check(full.PartUsedBytes.All(p => after.PartUsedBytes.TryGetValue(p.Key, out long used) && used > 0),
                      "each drive's used space is kept for its part");

                // a file put on the other drive without telling: a check that read that drive again would find it
                string unseen = Path.Combine(second, "folder 5", "unseen.bin");
                File.WriteAllBytes(unseen, new byte[4096]);
                string next = Path.Combine(first, "folder 4", "file 2.bin");
                File.Delete(next);
                after.RemoveMany(new[] { after.FindByPath(next) });
                var again = Scan(target, after, new[] { next });
                Check(again.FindByPath(next) < 0 && again.FindByPath(unseen) < 0,
                      "the drive nothing was changed on keeps its part as it was (not read again)");

                // without the changes named, every drive is read again
                var all = Scan(target, again);
                Check(all.FindByPath(unseen) >= 0 && !all.Notes.Any(n => n.StartsWith("Kept as they were", StringComparison.Ordinal)),
                      "a check without the changes named reads every drive again");

                // Simulate another app writing in a sibling while a file tool moves a file.
                // Even though BOTH drives were touched, only these two folders may be listed.
                string marker = Path.Combine(first, "folder 8", "external.bin");
                string from = Path.Combine(first, "folder 1", "file 0.bin");
                string to = Path.Combine(second, "folder 2", "moved.bin");
                File.WriteAllBytes(marker, new byte[128]);
                File.Move(from, to);
                using (var stop = new CancellationTokenSource())
                {
                    int started = 0;
                    ScanEngine.StartedForTests = _ => { if (++started == 2) stop.Cancel(); };
                    bool cancelled = false;
                    try
                    {
                        ScanEngine.Scan(new ScanOptions { Path = target, PreviousSet = all, ChangedPaths = new[] { from, to } },
                            new ScanProgress(), stop.Token);
                    }
                    catch (OperationCanceledException) when (stop.IsCancellationRequested) { cancelled = true; }
                    finally { ScanEngine.StartedForTests = null; }
                    Check(cancelled && all.FindByPath(from) >= 0 && all.FindByPath(to) < 0 && all.CheckStructure() == "",
                          "stopping a folder update on the second drive leaves the original results intact");
                }
                var progress = new ScanProgress();
                var moved = ScanEngine.Scan(new ScanOptions { Path = target, PreviousSet = all, ChangedPaths = new[] { from, to, to } },
                    progress, CancellationToken.None);
                Check(moved.RefreshFolders == 2 && progress.Files == 40 && moved.FindByPath(marker) < 0,
                      $"a move across drives reads only its two folders ({progress.Files} files)");
                Check(moved.FindByPath(from) < 0 && moved.FindByPath(to) >= 0 && all.FindByPath(from) >= 0 && all.FindByPath(to) < 0,
                      "both ends of the move update together without altering the previous snapshot");
                var refreshed = Scan(target, moved);
                Check(refreshed.FindByPath(marker) >= 0, "a manual rescan finds unrelated changes on the same drive");
                File.Move(to, from);
                var back = Scan(target, refreshed, new[] { Path.GetDirectoryName(to), Path.GetDirectoryName(from) });
                Check(back.RefreshFolders == 2 && RefreshCheck.Compare(sb, back, Scan(target), excuseLaterChanges: false),
                      "undo restores both branches and their parent totals");

                var single = Scan(first);
                string branch = Path.Combine(first, "folder 3", "new folder");
                string deep = Directory.CreateDirectory(Path.Combine(branch, "nested")).FullName;
                Directory.CreateDirectory(Path.Combine(deep, "empty"));
                string file = Path.Combine(deep, "copy.bin");
                File.Copy(from, file);
                var added = Scan(first, single, new[] { file, deep, branch });
                Check(added.RefreshFolders == 1 && added.FindByPath(file) >= 0 &&
                      RefreshCheck.Compare(sb, added, Scan(first), excuseLaterChanges: false),
                      "a copy picks up new nested folders including empty ones in a single scan");
                string renamed = Path.Combine(first, "folder 3", "renamed");
                Directory.Move(branch, renamed);
                var updated = Scan(first, added, new[] { branch, renamed });
                Check(updated.RefreshFolders == 1 && updated.FindByPath(branch) < 0 &&
                      RefreshCheck.Compare(sb, updated, Scan(first), excuseLaterChanges: false),
                      "a folder rename replaces the old branch without doubling its totals");
                string inside = Path.Combine(renamed, "nested", "copy.bin");
                File.WriteAllBytes(inside, new byte[32768]);
                var merged = ScanEngine.Scan(new ScanOptions { Path = first, PreviousSet = updated,
                    ChangedPaths = new[] { renamed }, Listings = new DirectoryScanner.FolderListings(new[] { renamed }) }, new ScanProgress(), CancellationToken.None);
                Check(merged.RefreshFolders == 1 && RefreshCheck.Compare(sb, merged, Scan(first), excuseLaterChanges: false),
                      "a merge into a known folder updates its nested contents");
                Directory.Delete(renamed, true);
                var removed = Scan(first, merged, new[] { inside });
                Check(removed.RefreshFolders == 1 && RefreshCheck.Compare(sb, removed, Scan(first), excuseLaterChanges: false),
                      "a gone subtree updates the nearest existing parent");
            }
            catch (Exception ex)
            {
                Check(false, "the check stopped: " + ex.Message);
            }
            finally
            {
                foreach (string root in new[] { first, second })
                    try { if (Directory.Exists(root)) Directory.Delete(root, true); }
                    catch (Exception ex) { sb.AppendLine("Could not remove " + root + ": " + ex.Message); }
            }
            sb.AppendLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
            return ok;
        }

        /// <summary>
        /// --verify-set-starts (administrator; only reads): a check of several drives reads of each hard disk just what changed since
        /// the last one, whatever SpaceTide itself did to the scan meanwhile: a file taken off it in place, the Recycle Bins listed
        /// again, one drive read again and the others kept, and no tree of a drive left but the saved one.
        /// </summary>
        public static bool Starts(StringBuilder sb, string target)
        {
            target = ScanSet.Canonical(target);
            var parts = ScanSet.Parts(target);
            var hard = parts.Where(drive => VolumeInfo.ForPath(drive) is var vol && vol.SeekPenalty == true && ScanEngine.CanUseMft(vol)).ToArray();
            if (parts.Length < 2 || hard.Length == 0)
            {
                sb.AppendLine("This check needs an administrator prompt and several drives, one of them an NTFS hard disk.");
                return false;
            }
            bool ok = true;
            void Check(bool pass, string what)
            {
                sb.AppendLine((pass ? "PASS  " : "FAIL  ") + what);
                ok &= pass;
            }
            FileTree Read(string what, FileTree previous, string[] changed = null, bool listFolders = true, bool saved = false)
            {
                // (a page that follows the folders has the drives read that changed, where else just their folders are listed)
                var progress = new ScanProgress { Live = listFolders ? null : new LiveScan(target) };
                var watch = Stopwatch.StartNew();
                var tree = ScanEngine.Scan(new ScanOptions { Path = target, PreviousSet = previous, ChangedPaths = changed, UseSavedDriveIndex = saved }, progress, CancellationToken.None);
                sb.AppendLine($"{watch.ElapsedMilliseconds,8:N0} ms  {what}  ({string.Join(", ", tree.DriveTimes.Select(d => d.Drive + " " + Format.Duration(d.Elapsed)))})");
                return tree;
            }
            bool Quick(FileTree tree, string[] of = null)
            {
                var read = (of ?? hard).Where(drive => !tree.Notes.Any(note => note.StartsWith(drive, StringComparison.OrdinalIgnoreCase) && note.Contains("checked against the change journal"))).ToArray();
                foreach (string note in tree.Notes.Where(note => read.Any(drive => note.StartsWith(drive, StringComparison.OrdinalIgnoreCase)))) sb.AppendLine("             " + note);
                return read.Length == 0;
            }

            var first = Read("all of it read", null);
            Check(hard.All(drive => first.RefreshDrives?.ContainsKey(drive) == true), "the scan keeps the tree of each hard disk: " + string.Join(", ", hard));
            ScanCache.Save(first);
            var now = Read("checked again", first);
            Check(Quick(now), "a check reads only what changed on the hard disks");

            int file = now.Descendants(now.FindByPath(hard[0])).First(i => !now.IsDir(i) && now.IsAlive(i) && !now.Has(i, NodeFlags.HardLink | NodeFlags.LinkDuplicate | NodeFlags.Metadata | NodeFlags.Virtual));
            string path = now.GetPath(file);
            now.RemoveMany(new[] { file });
            now = Read("after a file was taken off the scan", now);
            Check(Quick(now) && now.FindByPath(path) >= 0, "so it does after SpaceTide took a file off the scan, and finds the file that is still there");

            var bins = parts.Select(drive => Path.Combine(drive, "$Recycle.Bin")).Where(Directory.Exists).ToArray();
            var told = Read("the Recycle Bins named as changed", now, bins);
            Check(told.RefreshFolders == bins.Length, $"emptied Recycle Bins are listed again, and nothing else is read ({told.RefreshFolders} of {bins.Length})");
            now = Read("after that", told);
            Check(Quick(now), "the check after that reads only what changed");

            string one = Path.Combine(hard[0], "$Recycle.Bin");
            told = Read("the Recycle Bin of one drive named as changed", now, new[] { one });
            now = Read("that drive read again, the others kept", told, new[] { one }, listFolders: false);
            Check(now.Notes.Any(note => note.StartsWith(hard[0], StringComparison.OrdinalIgnoreCase) && note.Contains("checked against the change journal")), "a drive that is read again starts from its tree, too");
            now = Read("after that", now);
            Check(Quick(now), "and the drives that were kept have theirs for the next check");

            // (the index of a small one is not saved: reading it takes no longer)
            var saved = hard.Where(drive => first.RefreshDrives[drive].Mft.SaveWithTree).ToArray();
            now.RefreshDrives = null;
            now = Read("with nothing but the saved trees", now, bins, listFolders: false, saved: true);
            Check(Quick(now, saved), "without them the saved ones are used: " + (saved.Length == 0 ? "none here, their indexes are small" : string.Join(", ", saved)));

            // one drive alone: its scan has the place in Windows' record itself, and what SpaceTide changes makes a new one
            var single = new ScanOptions { Path = hard[0], UseSavedDriveIndex = true };
            var alone = ScanEngine.Scan(single, new ScanProgress(), CancellationToken.None);
            var own = ScanEngine.Scan(new ScanOptions { Path = hard[0], PreviousSet = alone, ChangedPaths = new[] { one } }, new ScanProgress(), CancellationToken.None);
            var clock = Stopwatch.StartNew();
            var again = ScanEngine.Refresh(own, new ScanOptions { Path = hard[0] }, new ScanProgress(), CancellationToken.None, out string why);
            sb.AppendLine($"{clock.ElapsedMilliseconds,8:N0} ms  {hard[0]} alone, after its Recycle Bin was named as changed  {again?.RefreshNote ?? why}");
            Check(alone.Mft != null && own.Mft == null && own.RefreshFolders == 1 && again?.Mft != null, "a scan of one hard disk is checked the same way after SpaceTide's own changes");

            // closed after the change, and started again
            ScanCache.Save(alone);
            clock.Restart();
            ScanCache.Save(own);
            sb.AppendLine($"{clock.ElapsedMilliseconds,8:N0} ms  that scan saved");
            if (alone.Mft.SaveWithTree)
            {
                clock.Restart();
                var opened = ScanCache.Load(ScanCache.Find(hard[0]).File, 30);
                long load = clock.ElapsedMilliseconds;
                clock.Restart();
                again = ScanEngine.Refresh(opened, new ScanOptions { Path = hard[0] }, new ScanProgress(), CancellationToken.None, out why);
                sb.AppendLine($"{clock.ElapsedMilliseconds,8:N0} ms  {hard[0]} alone, after a restart (the saved scan opened in {load:N0} ms)  {again?.RefreshNote ?? why}");
                Check(again?.Mft != null && opened.Mft == null, "so it is after SpaceTide was closed and started again");
                ScanCache.Save(own);
                clock.Restart();
                var plain = ScanEngine.Scan(single, new ScanProgress(), CancellationToken.None);
                sb.AppendLine($"{clock.ElapsedMilliseconds,8:N0} ms  the same without the window");
                Check(plain.Notes.Any(note => note.Contains("checked against the change journal")), "and in a scheduled check");
                ScanCache.Save(again);
                Check(ScanCache.Load(ScanCache.Find(hard[0]).File, 30).Mft != null && ScanCache.Starts().Count == 0, "then the drive's own file has its index again");
            }

            var full = Read("all of it read", null);
            // (each checked once more: programs change something on a drive between two reads of it)
            again = again == null ? null : ScanEngine.Refresh(again, new ScanOptions { Path = hard[0] }, new ScanProgress(), CancellationToken.None, out _);
            now = Read("checked again", now);
            Check(again != null && RefreshCheck.Compare(sb, again, FileTree.FolderFromScan(full, full.FindByPath(hard[0]), hard[0]), excuseLaterChanges: false, exact: false), "the scan of one hard disk has what a full one has");
            Check(RefreshCheck.Compare(sb, now, full, excuseLaterChanges: false, previousFull: first, exact: false), "the scan has what a full one has");
            sb.AppendLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
            return ok;
        }
    }
}
