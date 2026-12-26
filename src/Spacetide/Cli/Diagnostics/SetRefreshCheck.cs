using System;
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
    }
}
