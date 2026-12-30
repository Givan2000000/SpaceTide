using System;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Organize;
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
                // Names from another file system may contain characters that Windows does not allow when creating files.
                bool Protected(string path) => safety.ProgramFile(tree, new DupFile { Path = path, Node = tree.FindByPath(copy) });
                check(Protected(b + @"\sub<folder>\game?.bin") && !Protected(b + @"2\sub<folder>\game?.bin"),
                    "only files inside the installed folder are protected, even with names Windows cannot create");
                check(Protected(b + @"\sub\one.bin") && Protected(b + @"\sub\two.bin") &&
                      !Protected(b + @"2\su\two.bin") && Protected(b.ToUpperInvariant() + @"\sub\three.bin"),
                    "a shared parent slot still distinguishes same-length folders and catches a differently cased program path");
                var roots = new DuplicateSafety(new[] { @"S:\", @"\\server\games\" });
                bool UnderRoot(string path) => roots.ProgramFile(tree, new DupFile { Path = path, Node = tree.FindByPath(copy) });
                check(UnderRoot(@"S:\data\copy.bin") && UnderRoot(@"\\server\games\sub\copy.bin") && !UnderRoot(@"\\server\other\copy.bin"),
                    "drive and share roots protect their own files including nested folders");
                var libraries = new DuplicateSafety(new[] { @"z:\Games", "a:" });
                bool InLibrary(string path, string source) => libraries.ProgramFile(tree, new DupFile { Path = path, Node = tree.FindByPath(source) });
                check(InLibrary(@"A:\data.bin", copy) && InLibrary(@"Z:\games\sub\data.bin", copy) &&
                      !InLibrary(@"Z:\games2\data.bin", copy) && !InLibrary(@"B:\games\data.bin", copy) &&
                      InLibrary(@"B:\games\library.dll", original),
                    "only drives without a matching program folder can skip the folder lookup, never the file type check");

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
                FileHistory.Removal Told(string tool, Action<FileHistory> does)
                {
                    string file;
                    using (var log = new FileHistory(tool)) { does(log); file = log.LogFile; }
                    var told = FileHistory.ReadRemoval(file, CancellationToken.None);
                    using (var items = new LogItems(new LoggedAction { Log = file, Removal = told }, CancellationToken.None))
                        check(items.Count == told.Items, "the list of a run has the items it counts (" + tool + ", " + told.Items + ")");
                    File.Delete(file);
                    return told;
                }
                var emptied = Told("Delete", log => { log.Record(FileHistory.Emptied, "Recycle Bin", 4096, "12"); (log.Stopped, log.Left) = (true, 3); });
                check(emptied.Emptied && emptied.EmptiedItems == 12 && emptied.Bytes == 4096 && emptied.Items == 0 && emptied.Stopped && emptied.Left == 3 && !emptied.Unknown,
                    "emptying the Recycle Bin says how many items went, their size and what stayed when it was stopped");
                var beside = Told("Cleanup", log => { log.Record(FileHistory.Deleted, copy, 4); log.Record(FileHistory.Emptied, "Recycle Bin", 100, "2"); });
                check(beside.Items == 1 && beside.Deleted == 1 && beside.EmptiedItems == 2 && beside.Bytes == 104, "a bin emptied by a cleanup counts beside the files it deleted");
                var stored = Told("Compress", log => { (log.Method, log.Freed) = ("LZX", -7); log.Record(FileHistory.Compressed, original, 4); log.Record(FileHistory.Compressed, copy, 4); });
                check(stored.Stored == 2 && stored.Storage == FileHistory.Compressed && stored.Freed == -7 && stored.Method == "LZX" && stored.Bytes == 8,
                    "compressed files are in the history with the method and what it changed on the disk");
                var made = Told("commander", log => log.Record(FileHistory.Created, Path.Combine(b, "New folder")));
                check(made.Created == 1 && made.First == Path.Combine(b, "New folder") && made.Folder == b && made.Bytes == 0, "a new folder is in the history");
                var app = Told("Apps", log => log.Record(FileHistory.Uninstalled, "An App 2", 300));
                check(app.App == "An App 2" && app.Bytes == 300 && app.Items == 0 && !app.Unknown, "an uninstalled app is in the history");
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
                Records(folder, check);
                var moved = LogItems.Parse("transfer\tC:\\a\tD:\\a\t8192\t1\t1\t5\t1\t7\t7\tdirectory\t3\t4", true);
                var one = LogItems.Parse("transfer\tC:\\a.txt\tD:\\a.txt\t8192\t1\t1\t5\t1\t7\t7\tfile", true);
                check(moved.Folder && moved.Size < 0 && moved.Path == "C:\\a" && !one.Folder && one.Size == 8192,
                    "a folder moved whole is a folder in the action log, not a file of the size of its entry");
            }
            finally { Environment.SetEnvironmentVariable("SPACETIDE_DATA", previous); }
        }

        static void Records(string folder, Action<bool, string> check)
        {
            string file = Path.Combine(folder, "short.log");
            File.WriteAllLines(file, new[] { "Cleanup", FileHistory.Emptied + "\tRecycle Bin\t-1\t",
                FileHistory.Deleted + "\tQ:\\old.txt\t12\t", FileHistory.Deleted + "\tQ:\\second.txt\t3\t" });
            var action = new LoggedAction { Log = file };
            var row = new NameSearch.Row { Text = "Deleted permanently", Size = 15, Modified = new DateTime(2024, 6, 7, 12, 0, 0).ToFileTime() };
            bool Found(string query) => ActionLog.Mentions(action, new NameSearch.Query(query), row, default);
            check(Found("size:15 date:2024") && !Found("size:16") && !Found("date:2023") &&
                  Found("deleted old.txt") && !Found("deleted *.dll") && Found("size:15 second*.txt") && !Found("!deleted"),
                "an action has its own time, size and title when filtering the files of a mixed cleanup");
            using var items = new LogItems(action, default);
            check(items.Count == 2 && items[0].Path == @"Q:\old.txt" && items[1].Size == 3 && items.Largest == 12,
                "emptying the Recycle Bin is an action and does not add a file to the list");
            check(items.Order(null, true, default) == null && items.Order(null, false, default).SequenceEqual(new[] { 1, 0 }),
                "the largest first needs no index here, and the smallest first reverses the items");
            string replacement = File.ReadAllText(file).Replace("second.txt", "edited.txt");
            check(items[0].Size == 12, "read a row before the record changes");
            File.WriteAllText(file, replacement);
            check(items[1].Path == @"Q:\edited.txt", "the next row reflects a change even when the record has the same length");
            check(items[0].Size == 12, "a row just read is available before the record is shortened");
            File.WriteAllText(file, "");
            var ahead = items[1];
            check(ahead.Path == "" && ahead.Other == "" && ahead.Size < 0, "a buffered next row is unavailable too when the file was shortened");
            var missing = items[0];
            check(missing.Path == "" && missing.Other == "" && missing.Size < 0, "an indexed record shortened while open has no paths to act on");

            string changed = Path.Combine(folder, "change.log");
            File.WriteAllText(changed, "Delete\n" + FileHistory.Deleted + "\tQ:\\old\t10\t\n");
            var before = FileHistory.ReadRemoval(changed, default);
            check(before.Bytes == 10 && FileHistory.ReadRemoval(changed, default) == before, "an unchanged removal reuses its totals");
            var written = File.GetLastWriteTimeUtc(changed);
            File.WriteAllText(changed, "Delete\n" + FileHistory.Deleted + "\tQ:\\new\t20\t\n");
            File.SetLastWriteTimeUtc(changed, written.AddMinutes(1));
            var after = FileHistory.ReadRemoval(changed, default);
            check(after.Bytes == 20 && after.First == @"Q:\new", "a rewritten removal of the same length has new paths and totals");

            string moved = Path.Combine(folder, "same-size.log");
            File.WriteAllText(moved, "# Moved files\nmove\tQ:\\old\tQ:\\out\t10\n");
            var original = new LoggedAction { Journal = moved };
            var again = new LoggedAction { Journal = moved };
            ActionLog.Read(original, null, default);
            ActionLog.Read(again, original, default);
            check(again.Run == original.Run && again.Run.Bytes == 10, "an unchanged journal reuses its summary");
            written = File.GetLastWriteTimeUtc(moved);
            File.WriteAllText(moved, "# Moved files\nmove\tQ:\\new\tQ:\\out\t20\n");
            File.SetLastWriteTimeUtc(moved, written.AddMinutes(1));
            var updated = new LoggedAction { Journal = moved };
            ActionLog.Read(updated, again, default);
            check(updated.Run.Bytes == 20 && updated.Run.From == @"Q:\new", "a rewritten journal of the same length has new paths and totals");

            string interrupted = Path.Combine(folder, "interrupted.log");
            File.WriteAllLines(interrupted, new[] { "Delete", FileHistory.Deleted + "\t\t100\t", FileHistory.Recycled + "\tQ:\\cut",
                FileHistory.Restored + "\tQ:\\left.txt", FileHistory.Recycled + "\t\t200\t", FileHistory.Recycled + "\tQ:\\left.txt\t7\t\t123",
                FileHistory.Recycled + "\tQ:\\back.txt\t5", FileHistory.Restored + "\tQ:\\back.txt\t5\t" });
            var removal = FileHistory.ReadRemoval(interrupted, default);
            var bin = FileHistory.RecycledItems(interrupted);
            using var removalItems = new LogItems(new LoggedAction { Log = interrupted, Removal = removal }, default);
            check(removal.Items == 2 && removal.Recycled == 2 && removal.Bytes == 12 && removal.Restored == 1 &&
                  removal.RestoredBytes == 5 && removal.First == @"Q:\left.txt" && removalItems.Count == 2 &&
                  bin.Count == 1 && bin[0] == (@"Q:\left.txt", 7L, 123L),
                "the summary, list and Undo agree when a deletion or a restore has an empty or cut-off name");

            string journal = Path.Combine(folder, "partial.log");
            File.WriteAllLines(journal, new[] { "# Moved files", "#kind move", "move\tQ:\\cut", "move\t\tQ:\\b\t100",
                "copy\tQ:\\a\tQ:\\b\0\t101", "kept\tQ:\\c\t\t102", "move\tQ:\\old<D83D>\tQ:\\new\t5\t1\t1\t3",
                "transfer\tQ:\\old\tQ:\\new\t0\t1\t1\t5\t1\t7\t7\tdirectory\t3\t4", "undid\t2", "undid\t7", "undid\t7" });
            var run = OrganizeRun.ReadHistoryRun(journal);
            using var listed = new LogItems(new LoggedAction { Journal = journal }, default);
            check(run.Files == 1 && run.Folders == 1 && run.Restored == 1 && run.RemainingFolders == 0 && run.Bytes == 5 &&
                  listed.Count == 2 && listed[1].Folder && listed[0].Path == run.From && run.From == "Q:\\old\uD83D" && run.To == listed[0].Other,
                "cut-off lines take no part in the totals, names or restored count and keep the later Undo line numbers");
            string pair = Path.Combine(folder, "pair.log");
            const string names = "move\tQ:\\old\tQ:\\part";
            File.WriteAllLines(pair, new[] { "# Moved files", names });
            using var shortList = new LogItems(new LoggedAction { Journal = pair }, default);
            check(OrganizeRun.ReadHistoryRun(pair).Files == 1 && shortList.Count == 1 && LogItems.Parse(names, true).Path == null &&
                  shortList[0].Path == "" && shortList[0].Other == "" && shortList[0].Size < 0,
                "a counted pair of names missing its size column has no paths to act on");

            string mixed = Path.Combine(folder, "long.log");
            string first = "move\tQ:\\";
            string name = new string('x', 16383 - first.Length) + "🧭" + new string('z', 20000);
            File.WriteAllText(mixed, first + name + "\tQ:\\new\t5\r\n\nmove\tQ:\\a\tQ:\\b\t2\nmove\tQ:\\c\tQ:\\d\t7");
            using var rows = new LogItems(new LoggedAction { Journal = mixed }, default);
            check(rows.Count == 3 && rows[0].Path == "Q:\\" + name && rows[1].Size == 2 && rows[2].Size == 7 &&
                  rows[1].Other == "Q:\\b" && rows[0].Size == 5 && rows[2].Path == "Q:\\c",
                "the action log reads across a split character and mixed line endings in any order, including the last line without a newline");
        }
    }
}
