using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--view log --action log-check: the action log with a thousand runs, its filters, its files and Undo; how much of it Settings keeps.</summary>
        async Task CheckLogs(string output)
        {
            const int total = 1031;
            string savedData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            string scratch = Path.Combine(Path.GetTempPath(), "spacetide-log-" + Guid.NewGuid().ToString("N"));
            var settings = Settings.Current;
            bool disabled = Settings.Disabled;
            var previousTree = AppState.I.Tree;
            int limit = settings.UndoHistoryLimit;
            var transferLimit = settings.TransferHistoryLimit;
            var report = new List<string>();
            bool ok = true;
            void Check(bool pass, string detail) { ok &= pass; report.Add((pass ? "PASS " : "FAIL ") + detail); }
            try
            {
                // Undo reads the folders again. Never rescan a demo or caller's drive.
                if (previousTree != null) AppState.I.SetTree(null);
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", scratch);
                Settings.Disabled = false;
                Directory.CreateDirectory(OrganizeRun.LogFolder);
                var started = new DateTime(2026, 1, 1);
                for (int i = 1; i <= total; i++)
                {
                    string file = OrganizeRun.NewLogFile(started.AddMinutes(i));
                    if (i == 1) file = Path.ChangeExtension(file, ".undone");
                    File.WriteAllText(file, $"# History test {i}\r\nmove\told\tnew\t3\t1\t1\t1\r\n");
                }
                ShowView("log");
                var log = GetView<LogView>("log");
                async Task Show()
                {
                    log.Reload();
                    await log.Settled();
                }
                async Task Filter(string words = "", int kinds = 0, int state = 0)
                {
                    log.FilterForTest(words, kinds, state);
                    await log.Settled();
                }
                int Bit(ActionSource.Did kind) => 1 << (int)kind;
                IEnumerable<ActionSource.Entry> Shown() => log.ShownForTest.Cast<ActionSource.Entry>();
                string Said() => string.Join(" | ", Shown().Take(12).Select(e => e.Title + " " + e.What + " " + e.Note + " " + e.Where));
                await Show();
                Check(log.ShownForTest.Count == total && Shown().First().Action.Run.Title == "History test 1031" && Shown().Last().Action.Run.Title == "History test 1" &&
                    Shown().Last().Undo == null && Shown().Count(e => e.Undo != null) == total - 1 && Shown().Select(e => e.Id).Distinct().Count() == total,
                    "All 1,031 runs are in one list, the newest first, each once; the one that was undone has no Undo." +
                    $" ({log.ShownForTest.Count} shown, {Shown().Count(e => e.Undo != null)} with Undo, first {Shown().First().Title} {Shown().First().Action.Run?.Title}, last {Shown().Last().Action.Run?.Title}, {Shown().Select(e => e.Id).Distinct().Count()} names)");

                ShowView("settings");
                var view = GetView<SettingsView>("settings");
                view.ShowCategory("data");
                UpdateLayout();
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    var dialog = OwnedWindows.OfType<Window>().Single(w => w.Title == "Keep fewer Undo records?");
                    Descendants<Button>(dialog).Single(b => Equals(b.Content, "Keep fewer runs")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }), DispatcherPriority.ApplicationIdle);
                Find<RadioButton>(view, b => b.GroupName == "settings-undo-history" && Equals(b.Content, "1,000")).IsChecked = true;
                for (int wait = 0; wait < 120 && OrganizeRun.HistoryFiles().Count > 1000; wait++) await Task.Delay(25);
                var retained = Settings.Read(Path.Combine(scratch, "settings.ini"));
                Find<Button>(view, b => Descendants<TextBlock>(b).Any(t => t.Text == "Open action log")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await log.Settled();
                Check(_current == "log" && log.ShownForTest.Count == 1000 && OrganizeRun.HistoryFiles().Count == 1000 && retained.UndoHistoryLimit == 1000,
                    "Confirming a smaller limit saves it and removes the 31 oldest records; the button in Settings opens the log without them." +
                    $" ({_current}, {log.ShownForTest.Count} shown, {OrganizeRun.HistoryFiles().Count} kept, limit {retained.UndoHistoryLimit})");
                await Filter(kinds: Bit(ActionSource.Did.Copied));
                Check(log.ShownForTest.Count == 0 && log.Hint.IsVisible && log.Hint.Heading == "Nothing matches" && log.ActiveFilters.IsVisible,
                    "A filter that nothing passes says so and stays in sight, to be taken off.");

                // Runs added while the log is open, as a paste in File Explorer would.
                for (int i = 1; i <= 101; i++)
                    CopyHistory.Record(new CopyResult { Files = 1, Bytes = i }, new[] { "source.txt" }, "Album " + i, "page", 0, TimeSpan.FromSeconds(1));
                string source = @"D:\Projects\Reports\2026\December\Drafts\Review\Weekly reports\Project documentation\Budget.xlsx";
                CopyHistory.Record(new CopyResult { Move = true, Removed = 2, Kept = 1, Stopped = true, Bytes = 12 << 20 },
                    new[] { source }, @"D:\Reports\Archive", "paste", 1, TimeSpan.FromSeconds(2));
                foreach (string title in new[] { "Renamed pictures", "Moved documents", "Sorted photos" })
                    File.WriteAllText(OrganizeRun.NewLogFile(started), "# " + title + "\r\nmove\told\tnew\t3\t1\t1\t1\r\n");
                await Show();
                log.List.SelectedIndex = -1;
                void Press(UIElement at, Key key) => at.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(at), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                Press(log.Search, Key.Down);
                Check(log.Search.Leads && log.List.SelectedItem is LogRow { IsDay: false } row && log.ShownForTest[0] == row.Entry, "Down in the box goes on to the first row of the list, past the day over it.");
                Check(log.ShownForTest.Count == 101 && Shown().First().Where.Contains("Album 101") && Shown().All(e => e.Undo == null && e.Folder != null),
                    "Reading it again shows the copies made meanwhile, under the filter that is on: " + log.ShownForTest.Count);
                await Filter("archive", Bit(ActionSource.Did.Moved));
                var stopped = Shown().SingleOrDefault();
                Check(stopped != null && stopped.Note == "Stopped" && stopped.Where.Contains(@"D:\Reports\Archive") && stopped.Facts().Any(f => f.About == "Done with" && f.Text == "File Explorer") &&
                    stopped.Facts().Any(f => f.About == "Not removed" && f.Text == "1 original") && stopped.Facts().Any(f => f.About == "Source" && f.Text == source),
                    "A move by File Explorer says that it was stopped, what is left at its source, and both full paths: " + Said());
                await Filter(kinds: Bit(ActionSource.Did.Renamed));
                Check(log.ShownForTest.Count == 1 && Shown().Single().Action.Run.Title == "Renamed pictures" && Shown().Single().Undo != null,
                    "Renames leaves out copies and moves: " + Said());

                // What each tool removes: recycled, permanent, a mix, duplicates linked, the Recycle Bin emptied. Recover puts files back.
                FileHistory Log(string tool) => new FileHistory(tool);
                string photos = Path.Combine(scratch, "Photos");
                Directory.CreateDirectory(photos);
                using (var run = Log("Delete"))
                {
                    run.Record(FileHistory.Recycled, Path.Combine(photos, "a.jpg"), 3 << 20);
                    run.Record(FileHistory.Recycled, Path.Combine(photos, "Trip", "b.jpg"), 1 << 20);
                }
                using (var run = Log("Files")) run.Record(FileHistory.Deleted, @"Q:\Old\setup.iso", 5L << 30);
                using (var run = Log("Files")) run.Record(FileHistory.Deleted, @"Q:\From Linux|old\notes.txt", 3);
                using (var run = Log("Duplicates"))
                {
                    run.Record(FileHistory.Recycled, @"Q:\Music\copy.mp3", 100, @"Q:\Music\song.mp3");
                    run.Record(FileHistory.Deleted, @"R:\Music\copy.mp3", 100, @"Q:\Music\song.mp3");
                }
                using (var run = Log("Cleanup")) run.Record(FileHistory.Emptied, "Recycle Bin");
                using (var run = Log("Recover")) run.Record(FileHistory.Restored, @"Q:\Back\c.txt", 1);
                await Show();
                await Filter(kinds: Bit(ActionSource.Did.Recycled) | Bit(ActionSource.Did.Deleted) | Bit(ActionSource.Did.Emptied));
                bool Has(string titled, string where, long bytes, bool undo) => Shown().Any(e => (e.Title + " " + e.What).Trim() == titled && e.Where == where && e.Bytes == bytes && e.Undo != null == undo);
                Check(log.ShownForTest.Count == 5 && Has("Recycled 2 items", photos, 4 << 20, true) && Has("Deleted permanently 1 item", @"Q:\Old", 5L << 30, false) &&
                    Has("Recycled 2 items", @"Q:\Music\copy.mp3 + 1 more", 200, true) && Has("Emptied Recycle Bin", "", -1, false) && Has("Deleted permanently 1 item", @"Q:\From Linux|old", 3, false),
                    "Each tool's removals show with their folder and size, what went to the Recycle Bin with Undo: " + Said());
                await Filter("setup.iso");
                Check(log.ShownForTest.Count == 1 && Shown().Single().Bytes == 5L << 30, "A file's name finds the run that deleted it: " + Said());
                await Filter(state: 2);
                Check(log.ShownForTest.Count == 0, "Of these runs none was undone: " + Said());
                await Filter(kinds: Bit(ActionSource.Did.Restored));
                Check(log.ShownForTest.Count == 1 && Shown().Single().What == "1 item", "What Recover brought back is an action too: " + Said());
                await Filter();
                log.Days.AskForTest(0, 0);
                await log.Settled();
                Check(log.ShownForTest.Count > 0 && log.ShownForTest.All(e => e.When.Date == DateTime.Today || e.When >= DateTime.Today.AddDays(-31)) && log.ShownForTest.Count < 1000,
                    "A bar of the chart shows its days alone: " + log.ShownForTest.Count);

                ShowView("settings");
                view.ShowCategory("data");
                UpdateLayout();
                RadioButton Unit(string label) => Find<RadioButton>(view,
                    b => b.GroupName == "settings-transfer-limit" && Equals(b.Content, label));
                var amount = Find<TextBox>(view, b => AutomationProperties.GetAutomationId(b) == "settings-transfer-amount");
                var apply = ((StackPanel)amount.Parent).Children.OfType<Button>().Single();
                async Task ApplyLimit(bool confirm)
                {
                    var respond = Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var dialog = OwnedWindows.OfType<Window>().Single(w => w.Title == "Limit transfer history?");
                        if (confirm) Descendants<Button>(dialog).Single(b => Equals(b.Content, "Apply limit"))
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        else dialog.Close();
                    }), DispatcherPriority.ApplicationIdle);
                    apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    respond.Abort();
                    for (int wait = 0; wait < 150 && !amount.IsEnabled; wait++) await Task.Delay(20);
                }
                string fileName = Path.Combine(scratch, "settings.ini");
                Check(Unit("All runs").IsChecked == true && CopyHistory.Read().Count == 102 &&
                    retained.TransferHistoryLimit.Value == 0, "The Undo limit leaves unlimited transfer history selected.");
                Unit("Run count").IsChecked = true;
                amount.Text = "0";
                bool invalid = !apply.IsEnabled;
                amount.Text = "2147483648";
                invalid &= !apply.IsEnabled;
                amount.Text = "7";
                Check(invalid && apply.IsEnabled, "A run limit must be a positive whole number.");
                await ApplyLimit(false);
                Check(Unit("All runs").IsChecked == true && CopyHistory.Read().Count == 102 &&
                    Settings.Read(fileName).TransferHistoryLimit.Value == 0, "Cancelling a limit preserves the log and setting.");
                int undoCount = OrganizeRun.HistoryFiles().Count;
                Unit("Run count").IsChecked = true;
                amount.Text = "7";
                await ApplyLimit(true);
                CopyHistory.Record(new CopyResult { Files = 2 }, new[] { "source" }, "newest", "paste", 0, TimeSpan.Zero);
                var kept = CopyHistory.Read();
                Check(kept.Count == 7 && kept[0].Target == "newest" && kept[1].Move &&
                    Settings.Read(fileName).TransferHistoryLimit.Value == 7 && OrganizeRun.HistoryFiles().Count == undoCount,
                    "A custom run count persists and applies to later transfers without trimming Undo.");
                Unit("Size (MiB)").IsChecked = true;
                amount.Text = "15";
                await ApplyLimit(true);
                var savedSize = Settings.Read(fileName).TransferHistoryLimit;
                Check(savedSize.BySize && savedSize.Value == 15 && CopyHistory.Read().Count == 7,
                    "The size unit and custom MiB value survive a reload.");
                Unit("All runs").IsChecked = true;
                var savedAll = Settings.Read(fileName);
                Check(savedAll.TransferHistoryLimit.Value == 0 && savedAll.UndoHistoryLimit == 1000 &&
                    CopyHistory.Read().Count == 7, "All runs survives a reload independently of the Undo preference.");
                var legacy = new Dictionary<string, string> { ["UndoHistoryLimit"] = "100" };
                bool inherited = Settings.ReadTransferLimit(legacy).Value == 100;
                legacy["TransferHistoryLimit"] = "-8 MiB";
                Check(inherited && Settings.ReadTransferLimit(legacy).Value == 0,
                    "Old shared limits migrate. A malformed transfer setting never removes history.");
                Find<RadioButton>(view, b => b.GroupName == "settings-undo-history" && Equals(b.Content, "All runs")).IsChecked = true;
                // A real move, undone in part and then through the page's own Undo.
                var example = Directory.CreateDirectory(Path.Combine(scratch, "example"));
                var target = Directory.CreateDirectory(Path.Combine(scratch, "archive"));
                Step Item(string name)
                {
                    string path = Path.Combine(example.FullName, name);
                    File.WriteAllText(path, name);
                    var item = new FileInfo(path);
                    return new Step { From = new Source { Path = path, Size = item.Length, Modified = item.LastWriteTimeUtc.ToFileTimeUtc() },
                        To = Path.Combine(target.FullName, name) };
                }
                async Task Undo(string title, Func<bool> done, string about, bool cancel = false)
                {
                    // (the question comes once the record was read; another one than this is closed and reported)
                    var asked = new List<string>();
                    var answer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(20) };
                    answer.Tick += (s, e) =>
                    {
                        if (OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible) is not Window prompt) return;
                        answer.Stop();
                        asked.Add(prompt.Title + "\n" + string.Join("\n", Descendants<TextBlock>(prompt).Select(t => t.Text)));
                        Descendants<Button>(prompt).Single(b => Equals(b.Content, cancel ? "Cancel" : "Undo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    };
                    answer.Start();
                    log.UndoChosen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for (int wait = 0; wait < 200 && !done(); wait++) await Task.Delay(25);
                    answer.Stop();
                    Check(asked.Count == 1 && asked[0].StartsWith(title + "\n", StringComparison.Ordinal) && asked[0].Contains(about), "Undo asks \"" + title + "\" and names the run: " + string.Join(" | ", asked).Replace("\n", ", "));
                    await Task.Delay(100);
                    await log.Settled();
                }
                var one = Item("one.txt");
                var two = Item("two.txt");
                string journal = OrganizeRun.ApplySteps(new[] { one, two }, "Moved two reports", new OrganizeRun.Progress(), default);
                File.WriteAllText(two.From.Path, "occupied");
                int restored = OrganizeRun.Undo(journal, new OrganizeRun.Progress(), default, out var problems);
                Check(restored == 1 && problems.Count == 1 && File.ReadAllText(two.From.Path) == "occupied" &&
                    File.ReadAllText(two.To) == "two.txt", "Partial Undo leaves a conflicting file and its moved counterpart intact.");
                ShowView("log");
                await log.Settled();
                await Filter("two.txt");
                var retry = log.PickForTest(0);
                Check(log.ShownForTest.Count == 1 && retry.Undo == "Undo 1 left…" && retry.Note == "1 put back" && log.UndoChosen.IsEnabled,
                    "Partial Undo says how many came back and offers the rest: " + Said());
                File.WriteAllText(one.From.Path, "edited after restore");
                File.Move(two.From.Path, Path.Combine(example.FullName, "occupied.txt"));
                await Undo("Put 1 file back?", () => File.Exists(Path.ChangeExtension(journal, ".undone")), "Moved 2 files");
                Check(Shown().Single().Note == "Undone" && Shown().Single().Undo == null && !log.UndoChosen.IsEnabled && File.ReadAllText(one.From.Path) == "edited after restore" &&
                    File.ReadAllText(two.From.Path) == "two.txt" && !File.Exists(two.To), "Undo again restores the rest alone, and the same run then says it was undone: " + Said());

                // Explorer moves refuse AppData, including the normal Windows temp folder.
                string transfer = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), "transfer-" + Guid.NewGuid().ToString("N"));
                example = Directory.CreateDirectory(Path.Combine(transfer, "source"));
                target = Directory.CreateDirectory(Path.Combine(transfer, "archive"));
                // A mixed rename can put the folder back first. Only a file is left for the retry.
                var draft = Item("draft.txt");
                string draftDir = Directory.CreateDirectory(Path.Combine(example.FullName, "draft-folder")).FullName;
                string final = Path.Combine(example.FullName, "final.txt");
                var mixed = RenameView.Added(RenameList.Empty, new[] { draft.From.Path, draftDir }, Array.Empty<string>(), false, null, default, allowDirectories: true);
                var rename = RenamePlan.Make(mixed, new[] { new Rule(RuleKind.Replace) { Text = "draft", With = "final" } }, ClashMode.Skip);
                string renamed = RenameRun.Apply(rename, "Renamed two items", new OrganizeRun.Progress(), default);
                File.WriteAllText(draft.From.Path, "busy");
                Check(OrganizeRun.Undo(renamed, new OrganizeRun.Progress(), default, out var conflicts) == 1 && conflicts.Count == 1 &&
                    Directory.Exists(draftDir) && File.ReadAllText(draft.From.Path) == "busy" && File.ReadAllText(final) == "draft.txt",
                    "A mixed rename restores the folder without overwriting a new file.");
                await Show();
                await Filter("draft.txt", Bit(ActionSource.Did.Renamed));
                var remaining = log.PickForTest(0);
                Check(remaining.Undo == "Undo 1 left…" && remaining.Note == "1 put back", "A mixed rename offers only what remains.");
                File.Move(draft.From.Path, Path.Combine(example.FullName, "busy.txt"));
                await Undo("Put 1 file back?", () => true, "Renamed 2 items", cancel: true);
                Check(File.Exists(renamed) && File.Exists(final) && !File.Exists(draft.From.Path) && log.UndoChosen.IsEnabled,
                    "Cancel leaves the journal, name and retry intact.");
                await Undo("Put 1 file back?", () => File.Exists(draft.From.Path), "Renamed 2 items");
                Check(File.ReadAllText(draft.From.Path) == "draft.txt" && !File.Exists(final) && Directory.Exists(draftDir) &&
                    Shown().Single().Note == "Undone" && !log.UndoChosen.IsEnabled, "The retry restores just the file and disables Undo.");

                File.Delete(draft.From.Path);
                File.Delete(Path.Combine(example.FullName, "busy.txt"));
                Directory.Delete(draftDir);
                var cut = Item("cut.txt");
                var paths = new[] { cut.From.Path };
                var plan = CopyPlan.Make(paths, target.FullName, CopyClash.Skip, 1, default, null, move: true);
                var moved = CopyRun.Run(plan, new CopyOptions { Move = true, RecordUndo = true }, default);
                CopyHistory.Record(moved, paths, target.FullName, "paste", 0, TimeSpan.FromMilliseconds(2));
                await Show();
                await Filter("cut.txt");
                var move = log.PickForTest(0) as ActionSource.Entry;
                var files = await log.FilesForTest(move);
                Check(log.ShownForTest.Count == 1 && (move.Title + " " + move.What) == "Moved 1 file" && move.Action.Copy != null && files.Count == 1 && files[0].Path == cut.From.Path &&
                    files[0].Other == cut.To && log.FactsForTest.Contains("File Explorer"), "A move by Explorer is one entry with its record and its files together: " + Said());
                await Undo("Put 1 file back?", () => File.Exists(cut.From.Path), "Moved 1 file to archive");
                Check(File.ReadAllText(cut.From.Path) == "cut.txt" && !File.Exists(cut.To) && log.ShownForTest.Count == 1 && Shown().Single().Note == "Undone",
                    "Undo restores the Explorer move and keeps a single entry: " + Said());
                // records of copies have a limit of their own: a move whose record went before its journal still says what it did
                plan = CopyPlan.Make(paths, target.FullName, CopyClash.Skip, 1, default, null, move: true);
                moved = CopyRun.Run(plan, new CopyOptions { Move = true, RecordUndo = true }, default);
                await Show();
                journal = Path.Combine(OrganizeRun.LogFolder, moved.UndoKey + ".log");
                Check(log.ShownForTest.Count == 2 && Shown().All(e => e.Title + " " + e.What == "Moved 1 file") && File.ReadLines(journal).First() == "# Moved items to archive" &&
                    LogView.TitleOf(new OrganizeRun.Run { Title = "Moved items to ", Files = 3 }) == "Moved 3 files" &&
                    LogView.TitleOf(new OrganizeRun.Run { Title = "Moved items to E:\\", Folders = 2 }) == "Moved 2 folders to E:\\" &&
                    LogView.TitleOf(new OrganizeRun.Run { Title = "Sorted 3 files", Files = 3 }) == "Sorted 3 files",
                    "A move whose copy record is gone is named as the others are: " + Said());
                Check(OrganizeRun.Undo(journal, new OrganizeRun.Progress(), default, out _) == 1 && File.Exists(cut.From.Path), "It can be undone too.");
                File.Delete(cut.From.Path);
                target.Delete();
                example.Delete();
                Directory.Delete(transfer);

                // Undo of a recycled run: a file of this check's own really goes to the Recycle Bin, and comes back from it
                string binFolder = Path.Combine(scratch, "Bin"), binned = Path.Combine(binFolder, "back from the bin " + Guid.NewGuid().ToString("N") + ".txt");
                Directory.CreateDirectory(binFolder);
                File.WriteAllText(binned, "bin");
                bool wentToBin = false;
                using (var run = Log("Delete"))
                    ShellRecycle.Run(new[] { binned }, IntPtr.Zero, (path, recycled) =>
                    {
                        wentToBin = recycled;
                        run.Record(recycled ? FileHistory.Recycled : FileHistory.Deleted, path, 3);
                    });
                Check(wentToBin && !File.Exists(binned), "The check's own file went to the Recycle Bin (" + binned + ").");
                await Show();
                await Filter(Path.GetFileName(binned));
                log.PickForTest(0);
                for (int wait = 0; wait < 200 && !log.FactsForTest.Contains("Now"); wait++) await Task.Delay(25);
                Check(log.ShownForTest.Count == 1 && Shown().Single().Undo == "Undo…" && log.FactsForTest.Contains("Everything is still in the Recycle Bin"),
                    "The recycled run shows with Undo and says that its file is still in the Recycle Bin: " + string.Join(" | ", log.FactsForTest));
                await Undo("Put 1 item back?", () => File.Exists(binned), "Recycled 1 item");
                Check(File.Exists(binned) && File.ReadAllText(binned) == "bin" && Shown().Single().Note == "Undone" && Shown().Single().Undo == null,
                    "Undo puts the recycled item back where it was, from the Recycle Bin, and the run then says it was undone: " + Said());

                // Mixed deletion records can have everything that was in the bin back, but a permanent loss remains.
                string mixedLog;
                using (var run = Log("Delete"))
                {
                    run.Record(FileHistory.Recycled, @"Q:\Mixed loss\first.txt", 100);
                    run.Record(FileHistory.Recycled, @"Q:\Mixed loss\second.txt", 200);
                    run.Record(FileHistory.Deleted, @"Q:\Mixed loss\gone.txt", 400);
                    mixedLog = run.LogFile;
                }
                var actions = new ActionSource();
                FileHistory.NoteRestored(mixedLog, new List<(string, long)> { (@"Q:\Mixed loss\first.txt", 100) });
                await Show();
                await Filter("gone.txt");
                Check(Shown().Single().Undo == "Undo 1 left…" && actions.Total(Shown()) == "600 B deleted" &&
                    Shown().Single().Named == "Recycled 2 items. Permanent deletion cannot be undone." &&
                    FileHistory.RecycledItems(mixedLog).Single().Path == @"Q:\Mixed loss\second.txt",
                    "A partial restore subtracts the bytes put back and offers only the remaining recycled item.");
                FileHistory.NoteRestored(mixedLog, new List<(string, long)> { (@"Q:\Mixed loss\second.txt", 200) });
                await Show();
                var loss = Shown().Single();
                Check(!loss.AllBack && loss.Note == "2 put back" && loss.Undo == null && loss.UndoTip == "Permanent deletion cannot be undone." &&
                    loss.Facts().Any(f => f.About == "Undo" && f.Text == "2 put back") && actions.Total(Shown()) == "400 B deleted",
                    "A permanent deletion stays in the total when all the recycled items are back. The run is not labeled Undone.");
                await Filter("gone.txt", state: 2);
                Check(!Shown().Any(), "Already undone excludes a run with permanent losses.");

                // What a run did not do is in its entry, and why an entry has no Undo.
                async Task<string> Told(string words)
                {
                    await Show();
                    await Filter(words);
                    await log.FilesForTest(log.PickForTest(0));
                    return Said() + " | " + string.Join(" | ", log.FactsForTest) + " | " + log.UndoChosen.ToolTip;
                }
                using (var record = new UndoLog("Renamed 9 files in 1 location", UndoLog.Renames))
                {
                    foreach (string name in new[] { "c", "a", "b" }) record.Write($@"move	Q:\Halfway\{name}.txt	Q:\Halfway\{name} new.txt	3	1	1	1".Replace("\\t", "\t"));
                    record.Finish(stopped: true, left: 6);
                }
                string told = await Told("Halfway");
                var halfway = (await log.FilesForTest(log.PickForTest(0))).Select(row => row.Name);
                Check(Shown().Single() is { Title: "Renamed", What: "3 files", Note: "Stopped" } && told.Contains("Not renamed | 6 items") && !told.Contains("9 files") && halfway.SequenceEqual(new[] { "a.txt", "b.txt", "c.txt" }),
                    "A stopped rename says how far it came and lists its files by name: " + told + " | " + string.Join(", ", halfway));
                using (var run = Log("Delete"))
                {
                    run.Method = "Zero 3 verified";
                    run.Record(FileHistory.Deleted, @"Q:\Films\first.mkv", 5);
                    run.Record(FileHistory.Damaged, @"Q:\Films\second.mkv", 5);
                    (run.Stopped, run.Left) = (true, 4);
                }
                told = await Told("Films");
                Check(Shown().Single() is { Title: "Deleted permanently", What: "1 item", Note: "Stopped", Undo: null } && told.Contains("Overwrite with zeros, 3\u00d7") && told.Contains("The final write is verified") &&
                    told.Contains("Not deleted | 4 files") && told.Contains("Partly overwritten | second.mkv") && told.EndsWith("Permanent deletion cannot be undone.", StringComparison.Ordinal),
                    "A stopped overwrite says its method, what is left and which file it damaged: " + told);
                CopyHistory.Record(new CopyResult { Files = 2 }, new[] { "plain.txt" }, "A plain copy", "page", 0, TimeSpan.Zero);
                await Show();
                await Filter("plain copy");
                log.PickForTest(0);
                told = Said() + " | " + log.UndoChosen.ToolTip;
                Check(!log.UndoChosen.IsEnabled && told.EndsWith("Undo is for what was moved, renamed or recycled.", StringComparison.Ordinal), "A copy says why it has no Undo: " + told);
                File.Delete(binned);
                Directory.Delete(binFolder);

                bool listed = false;
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    var window = OwnedWindows.OfType<Window>().Single(w => w.Title == "Undo needs attention");
                    try { listed = Find<ListBox>(window, list => list.Items.Count == 23 && list.ActualHeight > 60) != null; }
                    finally { window.Close(); }
                }), DispatcherPriority.ApplicationIdle);
                Dialogs.UndoProblems(this, 2, 1, Enumerable.Range(1, 23).Select(i => $"Issue [{i}]").ToList());
                Check(listed, "All problems of an Undo are in one list.");
                if (previousTree != null && Arg("--sample-data") != null)
                {
                    // Render the two different results pages behind the log. Neither is allowed to
                    // dismiss the other's result or start a new search in response to a log action.
                    AppState.I.SetTree(previousTree);
                    var delete = GetView<DeleteFilesView>("delete");
                    var duplicates = GetView<DuplicatesView>("dupes");
                    delete.PrepareForRender("done");
                    duplicates.PrepareForRender("copies|mark:Newest|done");
                    var result = duplicates.DoneHost.Content;
                    Check(delete.Picked.Outcome != null && result != null, "Both Recycle Bin results are open behind the log.");
                    await FollowRecycleUndo("-", Array.Empty<string>(), fromDuplicates: false);
                    Check(delete.Picked.Outcome == null && duplicates.DoneHost.Content == result, "Only the matching Delete result closes after Undo.");
                    await FollowRecycleUndo("demo", Array.Empty<string>(), fromDuplicates: false);
                    Check(duplicates.DoneHost.Content == null && duplicates.OtherStrip.Content == null, "Undo from the log also clears the Duplicates result.");
                }
                // Let the success notification clear before the picture is taken.
                for (int wait = 0; wait < 100 && ToastHost.IsVisible; wait++) await Task.Delay(50);
                await Filter();
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                settings.UndoHistoryLimit = limit;
                settings.TransferHistoryLimit = transferLimit;
                Settings.Disabled = disabled;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", savedData);
                settings.Apply();
                if (previousTree != null) AppState.I.SetTree(previousTree);
            }
            report.Add(ok ? "LOG CHECK PASSED" : "LOG CHECK FAILED");
            File.WriteAllLines(output + ".log.txt", report);
        }
    }
}
