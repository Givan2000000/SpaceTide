using System;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    internal static class FileHistoryFixtures
    {
        internal static void Run(string folder, Action<bool, string> check)
        {
            string previous = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(folder, "data"));
            try
            {
                string a = Directory.CreateDirectory(Path.Combine(folder, "installed")).FullName;
                string b = Directory.CreateDirectory(Path.Combine(folder, "other")).FullName;
                string original = Path.Combine(a, "library.dll"), copy = Path.Combine(b, "copy.bin"), alias = Path.Combine(b, "already-linked.bin");
                foreach (string path in new[] { original, copy, alias, Path.Combine(folder, "outside.bin") }) File.WriteAllText(path, "same");
                check(DuplicateFinder.ReplaceWithHardLink(original, alias, out _), "made two names of one file in separate selection roots");
                string target = ScanSet.Canonical(new[] { a, b, a });
                var tree = ScanEngine.Scan(new ScanOptions { Path = target, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
                int[] scopes = ScanSet.Parts(target).Select(tree.FindByPath).ToArray();
                var folderOnly = FileTree.FolderFromScan(tree, tree.FindByPath(a), a);
                check(folderOnly.RootPath == a && !folderOnly.IsSet && folderOnly.FindByPath(original) >= 0 && folderOnly.FindByPath(copy) < 0 &&
                      folderOnly.Files[folderOnly.Root] == tree.Files[tree.FindByPath(a)], "a single folder selected from a larger index has its own paths, file totals and history root");
                var groups = DuplicateFinder.Find(tree, scopes, new DupOptions { MinSize = 1 }, new DupProgress(), CancellationToken.None);
                check(groups.Count == 1 && groups[0].Files.Count == 2 && groups[0].Wasted == 4 && groups[0].Files.Any(f => f.Path == copy),
                    "a search across two locations finds a cross-folder match and counts existing hard links once");
                var safety = new DuplicateSafety(new[] { b });
                check(safety.ProgramFile(tree, new DupFile { Path = original, Node = tree.FindByPath(original) }) &&
                      safety.ProgramFile(tree, new DupFile { Path = copy, Node = tree.FindByPath(copy) }),
                    "both a library and an ordinary data file under an installed app are flagged for individual review");

                check(!DuplicateFinder.VerifiedCopy(original, alias, 4, out _) && DuplicateFinder.VerifiedCopy(original, copy, 4, out _) &&
                      !DuplicateFinder.VerifiedCopy(original, copy, 5, out _), "verification rejects existing aliases and changed sizes");
                check(!FastDelete.DeleteFile(b, out _) && File.Exists(copy), "a stale duplicate path that now names a directory cannot delete its contents");
                string missing = Path.Combine(b, "absent");
                using (var log = new FileHistory("Duplicates"))
                {
                    var progress = new FastDelete.Progress { Removed = (path, bytes) => log.Record(FileHistory.Deleted, path, bytes, original) };
                    FastDelete.Delete(new[] { copy, missing }, progress, CancellationToken.None);
                    log.Record(FileHistory.Linked, alias, 4, original);
                }
                LoggedAction Logged(int place)
                {
                    var action = ActionLog.All()[place];
                    ActionLog.Read(action, null, CancellationToken.None);
                    return action;
                }
                bool Mentions(LoggedAction action, string words) => ActionLog.Mentions(action, new NameSearch.Query(words), new NameSearch.Row { Text = "Removed" }, CancellationToken.None);
                var duplicates = Logged(0);
                using (var items = new LogItems(duplicates, CancellationToken.None))
                    check(ActionLog.All().Count == 1 && items.Count == 2 && items[0].Path == copy && items[0].Other == original && items[0].Size == 4 &&
                          items[1].Action == FileHistory.Linked && items[1].Path == alias && items.Sized && Mentions(duplicates, "COPY.BIN") &&
                          !Mentions(duplicates, "absent") && duplicates.Removal.Took is TimeSpan spent && spent >= TimeSpan.Zero,
                        "a run in the action log lists what it removed with the copy it kept, its time, is found by a name in it and omits a missing file");
                check(Mentions(duplicates, "removed copy.bin") && Mentions(duplicates, "*.bin") && Mentions(duplicates, copy) && Mentions(duplicates, "ext:bin !absent") &&
                      !Mentions(duplicates, "*.txt") && !Mentions(duplicates, "ext:txt") && !Mentions(duplicates, "size:>1mb"),
                    "an action is found by its title with a name in it, by a pattern, a path and an extension of its files, and not by what none of them has");
                string stoppedLog;
                using (var log = new FileHistory("Delete") { Method = "Zero 2 verified" })
                {
                    log.Record(FileHistory.Deleted, copy, 4);
                    log.Record(FileHistory.Damaged, alias, 4);
                    (log.Stopped, log.Left, stoppedLog) = (true, 3, log.LogFile);
                }
                var run = FileHistory.ReadRemoval(stoppedLog, CancellationToken.None);
                check(run.Method == "Zero 2 verified" && run.Stopped && run.Left == 3 && run.Deleted == 1 && run.Damaged == 1 && run.Bytes == 4 && run.Took != null,
                    "a stopped run says how it deleted, that it was stopped, what it did not do and which file it left damaged");
                File.Delete(stoppedLog);
                var pause = new WorkPause();
                var whole = System.Diagnostics.Stopwatch.StartNew();
                using (var log = new FileHistory("Delete") { Pause = pause })
                {
                    log.Record(FileHistory.Deleted, copy, 4);
                    pause.Set(true);
                    Thread.Sleep(300);
                    pause.Set(false);
                    stoppedLog = log.LogFile;
                }
                check(FileHistory.ReadRemoval(stoppedLog, CancellationToken.None).Took is TimeSpan worked && worked <= whole.Elapsed - TimeSpan.FromMilliseconds(290),
                    "the time a run took is without the time it was paused");
                File.Delete(stoppedLog);
                long earliest = DateTime.UtcNow.ToFileTimeUtc();
                using (var log = new FileHistory("Search"))
                {
                    log.Record(FileHistory.Recycled, original, 4);
                    log.Record(FileHistory.Deleted, copy, 4);
                    log.Record(FileHistory.Recycled, missing, -1);
                }
                string recycledLog = Directory.GetFiles(AppData.Sub("file-history"), "*.log").OrderBy(File.GetLastWriteTimeUtc).Last(file => File.ReadLines(file).First() == "Search");
                var went = FileHistory.RecycledItems(recycledLog);
                check(went.Count == 2 && went[0].Path == original && went[0].Size == 4 && went[1].Path == missing && went[1].Size == -1 &&
                      went.All(item => item.At >= earliest && item.At <= DateTime.UtcNow.ToFileTimeUtc()) &&
                      Mentions(new LoggedAction { Log = recycledLog }, original),
                    "history notes when each item went to the Recycle Bin");
                File.WriteAllLines(recycledLog, File.ReadAllLines(recycledLog).Select(line => string.Join("\t", line.Split('\t').Take(4))));
                check(FileHistory.RecycledItems(recycledLog).Select(item => item.At).SequenceEqual(new long[2]), "a history log from before that was noted still lists its items");
                File.AppendAllText(recycledLog, "\n" + FileHistory.Recycled + "\t" + a + "\\cut o" + new string('\0', 600));
                var cut = FileHistory.ReadRemoval(recycledLog, CancellationToken.None);
                string onlyZeros = Path.Combine(Path.GetDirectoryName(recycledLog), "20260101-000000-0000000-cut.log");
                File.WriteAllText(onlyZeros, "Search\n" + FileHistory.Deleted + "\tC:\\" + new string('\0', 600));
                var empty = FileHistory.ReadRemoval(onlyZeros, CancellationToken.None);
                File.Delete(onlyZeros);
                check(cut != null && cut.Recycled == 2 && cut.Deleted == 1 && cut.First == original && empty != null && empty.Deleted == 0 && empty.Folder == null &&
                      FileHistory.RecycledItems(recycledLog).Count == 2,
                    "a history log cut off when power was lost, which ends in zeros, still says what was removed before that");
                string legacy = Directory.CreateDirectory(Core.Organize.OrganizeRun.LogFolder).FullName;
                File.WriteAllLines(Path.Combine(legacy, "old.undone"), new[] { "# Rename", "move\tbefore\tafter\t12" });
                var renamed = ActionLog.All().Single(action => action.Journal != null);
                ActionLog.Read(renamed, null, CancellationToken.None);
                using (var items = new LogItems(renamed, CancellationToken.None))
                    check(renamed.Run.Undone && items.Count == 1 && items[0].Path == "before" && items[0].Other == "after" && Mentions(renamed, "before") && !Mentions(renamed, "copy.bin"),
                        "earlier rename runs, whether they were undone and their files are readable");
                var moved = LogItems.Parse("transfer\tC:\\a\tD:\\a\t8192\t1\t1\t5\t1\t7\t7\tdirectory\t3\t4", true);
                var one = LogItems.Parse("transfer\tC:\\a.txt\tD:\\a.txt\t8192\t1\t1\t5\t1\t7\t7\tfile", true);
                check(moved.Folder && moved.Size < 0 && moved.Path == "C:\\a" && !one.Folder && one.Size == 8192,
                    "a folder moved whole is a folder in the action log, not a file of the size of its entry");
            }
            finally { Environment.SetEnvironmentVariable("SPACETIDE_DATA", previous); }
        }
    }
}
