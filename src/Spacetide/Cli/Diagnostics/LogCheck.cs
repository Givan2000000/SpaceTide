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
        async Task<bool> CheckLogs(string output)
        {
            const int total = 1031;
            string savedData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            string scratch = Path.Combine(Path.GetTempPath(), "spacetide-log-" + Guid.NewGuid().ToString("N"));
            var settings = Settings.Current;
            bool disabled = Settings.Disabled;
            var previousTree = AppState.I.Tree;
            var limit = settings.UndoHistoryLimit;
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
                    Descendants<Button>(dialog).Single(b => Equals(b.Content, "Keep fewer records")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }), DispatcherPriority.ApplicationIdle);
                RadioButton UndoUnit(string label) => Find<RadioButton>(view, b => b.GroupName == "settings-undo-limit" && Equals(b.Content, label));
                var undoAmount = Find<TextBox>(view, b => AutomationProperties.GetAutomationId(b) == "settings-undo-amount");
                var undoApply = ((StackPanel)undoAmount.Parent).Children.OfType<Button>().Single();
                UndoUnit("Run count").IsChecked = true;
                bool offered = undoAmount.Text == "1000" && undoApply.IsEnabled;
                undoApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int wait = 0; wait < 120 && OrganizeRun.HistoryFiles().Count > 1000; wait++) await Task.Delay(25);
                var retained = Settings.Read(Path.Combine(scratch, "settings.ini"));
                Find<Button>(view, b => Descendants<TextBlock>(b).Any(t => t.Text == "Open action log")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await log.Settled();
                Check(_current == "log" && log.ShownForTest.Count == 1000 && OrganizeRun.HistoryFiles().Count == 1000 && offered && retained.UndoHistoryLimit.Value == 1000 && !retained.UndoHistoryLimit.BySize,
                    "Confirming a smaller limit saves it and removes the 31 oldest records; the button in Settings opens the log without them." +
                    $" ({_current}, {log.ShownForTest.Count} shown, {OrganizeRun.HistoryFiles().Count} kept, limit {retained.UndoHistoryLimit.Value})");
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
                log.ShowJobs(true);
                await log.Settled();
                Check(Shown().Any(e => e.Where.Contains("Album 101")) && Shown().Any(e => e.Where.Contains(@"D:\Reports\Archive")) &&
                    Shown().All(e => (e.Kinds & (Bit(ActionSource.Did.Copied) | Bit(ActionSource.Did.Moved))) != 0),
                    "Transfer history includes the page and Explorer together");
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
                log.ShowJobs(false);
                await log.Settled();
                Check(Shown().Count() == 5 && !Shown().Any(e => e.Where.Contains("Album 101")), "Deletion history excludes the transfers");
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

                // What else changes a drive: the bin emptied in part, made, stored in another way, an app uninstalled, files from elsewhere.
                var others = new List<string>();
                void Other(string tool, Action<FileHistory> does)
                {
                    using var run = Log(tool);
                    does(run);
                    others.Add(run.LogFile);
                }
                Other("Delete", run => { run.Record(FileHistory.Emptied, "Recycle Bin", 7 << 20, "12"); run.Left = 3; });
                Other("commander", run => run.Record(FileHistory.Created, @"Q:\Made\New folder"));
                Other("Compress", run => { (run.Method, run.Freed) = ("XPRESS4K", 600); run.Record(FileHistory.Compressed, @"Q:\Logs\a.log", 900); run.Record(FileHistory.Compressed, @"Q:\Logs\b.log", 100); });
                Other("Compress", run => run.Record(FileHistory.Decompressed, @"Q:\Logs\c.log", 50));
                Other("Apps", run => run.Record(FileHistory.Uninstalled, "Some App", 5 << 20));
                await Show();
                await Filter(kinds: Bit(ActionSource.Did.Created) | Bit(ActionSource.Did.Compressed) | Bit(ActionSource.Did.Uninstalled));
                Check(log.ShownForTest.Count == 4 && Has("Created 1 item", @"Q:\Made", -1, false) && Has("Compressed 2 items", @"Q:\Logs", 1000, false) &&
                    Has("Decompressed 1 item", @"Q:\Logs", 50, false) && Has("Uninstalled Some App", "", 5 << 20, false),
                    "New folders, compressed files and uninstalled apps have entries of their own: " + Said());
                var facts = Shown().Single(e => e.What == "2 items").Facts().Select(f => f.About + " " + f.Text).ToArray();
                Check(facts.Contains("Method XPRESS4K") && facts.Contains("Size on disk 600 B freed"), "Compression says its method and the space it gave back: " + string.Join(", ", facts));
                await Filter(kinds: Bit(ActionSource.Did.Emptied));
                var partly = Shown().Single(e => e.What == "12 items");
                Check(partly.Title == "Emptied Recycle Bin" && partly.Bytes == 7 << 20 && partly.Note == "Incomplete" && partly.UndoTip == "Permanent deletion cannot be undone." &&
                    partly.Facts().Any(f => f.About == "Not deleted" && f.Text == "3 items") && partly.Facts().Any(f => f.About == "Done with" && f.Text == "Delete"),
                    "A bin that was emptied in part says what went and what stayed: " + Said());
                foreach (string file in others) File.Delete(file);
                await Show();
                await Filter();
                Check(log.Days.BarHitsForTest(), "Only bars respond to a click, not blank days or the space around a bar.");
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
                Unit("Size (MB)").IsChecked = true;
                amount.Text = "15";
                await ApplyLimit(true);
                var savedSize = Settings.Read(fileName).TransferHistoryLimit;
                Check(savedSize.BySize && savedSize.Value == 15 && CopyHistory.Read().Count == 7,
                    "The size unit and custom MiB value survive a reload.");
                Unit("All runs").IsChecked = true;
                var savedAll = Settings.Read(fileName);
                Check(savedAll.TransferHistoryLimit.Value == 0 && savedAll.UndoHistoryLimit.Value == 1000 &&
                    CopyHistory.Read().Count == 7, "All runs survives a reload independently of the Undo preference.");
                var legacy = new Dictionary<string, string> { ["UndoHistoryLimit"] = "100" };
                bool inherited = Settings.ReadTransferLimit(legacy).Value == 100;
                legacy["TransferHistoryLimit"] = "-8 MiB";
                Check(inherited && Settings.ReadTransferLimit(legacy).Value == 0,
                    "Old shared limits migrate. A malformed transfer setting never removes history.");
                legacy["UndoHistoryLimit"] = "250000 MiB";
                legacy.Remove("TransferHistoryLimit");
                Check(Settings.ReadUndoLimit(legacy).BySize && Settings.ReadUndoLimit(legacy).Value == 250000 && Settings.ReadTransferLimit(legacy).Value == 0,
                    "An Undo limit can be any number of runs or MB, and one in MB is not taken for the transfers.");
                undoAmount = Find<TextBox>(view, b => AutomationProperties.GetAutomationId(b) == "settings-undo-amount");   // (the page was made again)
                undoApply = ((StackPanel)undoAmount.Parent).Children.OfType<Button>().Single();
                UndoUnit("Size (MB)").IsChecked = true;
                undoAmount.Text = "5";
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    var dialog = OwnedWindows.OfType<Window>().Single(w => w.Title == "Keep fewer Undo records?");
                    Descendants<Button>(dialog).Single(b => Equals(b.Content, "Keep fewer records")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }), DispatcherPriority.ApplicationIdle);
                undoApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // (more than all of them take: only the unit is another, and that is asked)
                var bySize = Settings.Read(fileName).UndoHistoryLimit;
                Check(UndoUnit("Size (MB)").IsChecked == true && bySize.BySize && bySize.Value == 5 && OrganizeRun.HistoryFiles().Count == undoCount,
                    $"The Undo history takes a size too, and nothing goes that fits. ({bySize.Value}, {bySize.BySize}, {UndoUnit("Size (MB)").IsChecked}, {OrganizeRun.HistoryFiles().Count} of {undoCount}, {OrganizeRun.HistoryBytes()} bytes)");
                UndoUnit("All runs").IsChecked = true;
                Check(Settings.Read(fileName).UndoHistoryLimit.Value == 0, "All runs of the Undo history survives a reload.");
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
                int pictured = 0;
                void PictureOf(Window prompt) => Cli.DeleteFilesPageCheck.CapturePicker((FrameworkElement)prompt.Content, prompt, $"{output}.undo-{++pictured}.png");
                async Task Undo(string title, Func<bool> done, string about, bool cancel = false)
                {
                    // (the question comes once the record was read; another one than this is closed and reported)
                    var asked = new List<string>();
                    var answer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(20) };
                    answer.Tick += (s, e) =>
                    {
                        if (OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible) is not Window prompt) return;
                        answer.Stop();
                        PictureOf(prompt);
                        asked.Add(prompt.Title + "\n" + string.Join("\n", Descendants<TextBlock>(prompt).Select(t => t.Text)));
                        Descendants<Button>(prompt).Single(b => Equals(b.Content, cancel ? "Cancel" : "Undo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    };
                    answer.Start();
                    log.UndoChosen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for (int wait = 0; wait < 200 && (asked.Count == 0 || !done()); wait++) await Task.Delay(25);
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
                Check(log.ShownForTest.Count == 1 && retry.Undo == "Undo 1 left…" && retry.Note == "1 restored" && log.UndoChosen.IsEnabled,
                    "Partial Undo says how many came back and offers the rest: " + Said());
                File.WriteAllText(one.From.Path, "edited after restore");
                File.Move(two.From.Path, Path.Combine(example.FullName, "occupied.txt"));
                await Undo("Restore 1 file?", () => File.Exists(Path.ChangeExtension(journal, ".undone")), "Moved 2 files");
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
                Check(remaining.Undo == "Undo 1 left…" && remaining.Note == "1 restored", "A mixed rename offers only what remains.");
                File.Move(draft.From.Path, Path.Combine(example.FullName, "busy.txt"));
                await Undo("Restore 1 file?", () => true, "Renamed 2 items", cancel: true);
                Check(File.Exists(renamed) && File.Exists(final) && !File.Exists(draft.From.Path) && log.UndoChosen.IsEnabled,
                    "Cancel leaves the journal, name and retry intact.");
                await Undo("Restore 1 file?", () => File.Exists(draft.From.Path), "Renamed 2 items");
                Check(File.ReadAllText(draft.From.Path) == "draft.txt" && !File.Exists(final) && Directory.Exists(draftDir) &&
                    Shown().Single().Note == "Undone" && !log.UndoChosen.IsEnabled, "The retry restores just the file and disables Undo.");

                // A file is moved, then renamed where it went: Undo of the move says that the new name goes first, and does both.
                var (stays, on) = (Item("kept.txt"), Item("on.txt"));
                string first = OrganizeRun.ApplySteps(new[] { stays, on }, "Moved items to " + target.FullName, new OrganizeRun.Progress(), default);
                string RenameTo(string file, string name) => RenameRun.Apply(RenamePlan.Make(
                    RenameView.Added(RenameList.Empty, new[] { file }, Array.Empty<string>(), false, null, default, allowDirectories: false),
                    new[] { new Rule(RuleKind.Replace) { Text = Path.GetFileNameWithoutExtension(file), With = name } }, ClashMode.Skip), "Renamed 1 file", new OrganizeRun.Progress(), default);
                string next = RenameTo(on.To, "later");
                await Show();
                await Filter("kept.txt");
                log.PickForTest(0);
                await Undo("Restore 2 files?", () => File.Exists(on.From.Path) && File.Exists(stays.From.Path), "These later changes must be undone first:\nRenamed 1 file in archive\n");
                Check(!File.Exists(first) && !File.Exists(next) && File.ReadAllText(on.From.Path) == "on.txt" && !Directory.EnumerateFileSystemEntries(target.FullName).Any(),
                    "Undo of a move also undoes the later rename of what it moved.");
                // What cannot go back is said before anything is done, and the rest still can.
                (stays, on) = (Item("kept.txt"), Item("on.txt"));
                first = OrganizeRun.ApplySteps(new[] { stays, on }, "Moved items to " + target.FullName, new OrganizeRun.Progress(), default);
                File.AppendAllText(on.To, " edited");
                await Show();
                await Filter("kept.txt");
                log.PickForTest(0);
                await Undo("Restore 1 item?", () => File.Exists(stays.From.Path), "Cannot be restored: 1 item");
                Check(File.ReadAllText(on.To) == "on.txt edited" && !File.Exists(on.From.Path) && File.Exists(first) && !OwnedWindows.OfType<Window>().Any(w => w.IsVisible),
                    "A file changed since stays where it is, and is not reported a second time.");
                bool said = false;
                var closing = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(20) };
                closing.Tick += (s, e) =>
                {
                    if (OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible) is not Window prompt) return;
                    closing.Stop();
                    PictureOf(prompt);
                    said = prompt.Title == "Cannot be undone" && !Descendants<Button>(prompt).Any(b => Equals(b.Content, "Undo"));
                    prompt.Close();
                };
                closing.Start();
                int logged = Core.ErrorLog.All().Count;
                log.UndoChosen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int wait = 0; wait < 200 && !said; wait++) await Task.Delay(25);
                closing.Stop();
                Check(said && File.Exists(on.To) && Core.ErrorLog.All().Count == logged, "Where nothing can go back, that is said and why; it is no error.");
                File.Delete(on.To);
                File.Delete(stays.From.Path);
                File.Delete(first);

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
                await Undo("Restore 1 file?", () => File.Exists(cut.From.Path), "Moved 1 file to archive");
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
                await Undo("Restore 1 item?", () => File.Exists(binned), "Recycled 1 item");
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
                Check(!loss.AllBack && loss.Note == "2 restored" && loss.Undo == null && loss.UndoTip == "Permanent deletion cannot be undone." &&
                    loss.Facts().Any(f => f.About == "Undo" && f.Text == "2 restored") && actions.Total(Shown()) == "400 B deleted",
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
                string halfwayLog;
                using (var record = new UndoLog("Renamed 9 files in 1 location", UndoLog.Renames))
                {
                    foreach (string name in new[] { "c", "a", "b" }) record.Write($@"move	Q:\Halfway\{name}.txt	Q:\Halfway\{name} new.txt	3	1	1	1".Replace("\\t", "\t"));
                    halfwayLog = record.Finish(stopped: true, left: 6);
                }
                string told = await Told("Halfway");
                var halfway = (await log.FilesForTest(log.PickForTest(0))).Select(row => row.Name);
                Check(Shown().Single() is { Title: "Renamed", What: "3 files", Note: "Stopped" } && told.Contains("Not renamed | 6 items") && !told.Contains("9 files") && halfway.SequenceEqual(new[] { "a.txt", "b.txt", "c.txt" }),
                    "A stopped rename says how far it came and lists its files by name: " + told + " | " + string.Join(", ", halfway));
                Check(log.HasItemMenuForTest(0), "A listed file has commands while its paths are current.");
                var saved = File.ReadAllText(halfwayLog);
                try
                {
                    File.WriteAllText(halfwayLog, saved.Replace("a new.txt", "z new.txt"));
                    Check(!log.HasItemMenuForTest(0) && log.HasItemMenuForTest(1), "A replaced destination loses its commands, another row keeps them.");
                    File.WriteAllText(halfwayLog, "");
                    Check(!log.HasItemMenuForTest(1), "A displayed row has no file commands after its record is shortened.");
                }
                finally { File.WriteAllText(halfwayLog, saved); }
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
                told = await Told("plain copy");
                Check(!log.UndoChosen.IsEnabled && told.Contains("Undo | Undo is for what was moved, renamed or recycled.") &&
                    told.EndsWith("Undo is for what was moved, renamed or recycled.", StringComparison.Ordinal), "A copy says why it has no Undo: " + told);
                // A recorded path whose bin contents have gone must lose Undo on both surfaces.
                string gone = Path.Combine(binFolder, "absent-" + Guid.NewGuid().ToString("N") + ".txt");
                using (var run = Log("Delete")) run.Record(FileHistory.Recycled, gone, 12);
                using (var run = Log("Cleanup")) run.Record(FileHistory.Emptied, "Recycle Bin", 12, "1");
                await Show();
                await Filter(Path.GetFileName(gone));
                Check(Shown().Single().Undo == null, "After emptying, a missing item has no Undo even before selecting its row.");
                log.PickForTest(0);
                for (int wait = 0; wait < 200 && !log.FactsForTest.Contains("Now"); wait++) await Task.Delay(25);
                Check(log.FactsForTest.Contains("No longer in the Recycle Bin") && !log.FactsForTest.Contains("Puts everything back where it was") &&
                    Shown().Single().Undo == null && !log.UndoChosen.IsEnabled && !log.UndoChosen.IsVisible && log.CopyPaths.IsVisible,
                    "An absent recycled file loses both Undo buttons, keeping Copy paths.");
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
                    duplicates.PrepareForRender("copies|mark:Newest|done");
                    var copies = ((DockPanel)duplicates.DoneHost.Content).Children.OfType<CopyTable>().Single().List.Items.OfType<GoingCopy>().ToArray();
                    Check(copies.Length > 0 && copies.All(c => c.Recycled && c.Done == "Recycled") && duplicates.Bar.Undo() != null,
                        "Copies sent to the bin say Recycled and offer Undo.");
                    BinEmptied(null);
                    Check(copies.Length > 0 && copies.All(c => !c.Recycled && c.Done == "Deleted permanently") && duplicates.Bar.Undo() == null,
                        "Emptying the bin updates each copy and removes the Duplicates undo action.");
                }
                // ---- the error log: what failed, not every warning
                string records = Path.Combine(scratch, "ErrorLog");
                int Kept() => Directory.Exists(records) ? Directory.GetFiles(records, "*.error").Length : 0;
                int before = ErrorLog.All().Count;   // (of the Undo above that did not work)
                foreach (string record in Directory.GetFiles(records)) File.Delete(record);
                ShowView("errors");
                var errors = GetView<LogView>("errors");
                async Task ShowErrors(string words = "")
                {
                    errors.Reload();
                    errors.FilterForTest(words, 0, 0);
                    await errors.Settled();
                }
                await ShowErrors();
                int none = errors.ShownForTest.Count;
                Toast("Choose a folder first.", kind: NoteKind.Problem);
                Toast("Copied.", kind: NoteKind.Done);
                await ShowErrors();
                Check(before > 0 && none == 0 && errors.ShownForTest.Count == 0, "What an Undo could not do is an error; a warning is none.");
                Toast("Could not save settings: The disk is full.", kind: NoteKind.Failure);
                Toast("Could not save settings: The disk is full.", kind: NoteKind.Failure);
                ErrorLog.Add("copy", "2 files could not be copied.", new[] { (@"Q:\Photos\one, two.jpg", "Access is denied."), (@"Q:\Photos\b.jpg", "") });
                ErrorLog.Add("delete", "Many", Enumerable.Range(0, 700).Select(i => ($@"Q:\Many\{i}.txt", "In use")));
                await ShowErrors();
                var failed = errors.ShownForTest.Cast<ErrorSource.Entry>().ToArray();
                Check(failed.Length == 3 && failed[0].Error is { Count: 700, Files: { Length: 500 } } && failed[1].Error.Files[0] == (@"Q:\Photos\one, two.jpg", "Access is denied.") && failed[2].Error.Files.Length == 0,
                    $"What failed is listed with its files and reasons, the newest first, the same twice only once, a long list cut at 500 ({failed.Length} listed).");
                string csv = Path.Combine(scratch, "errors.csv");
                int lines = Export.WriteErrors(errors.ShownForTest.ToList(), csv, default);
                var written = File.ReadAllLines(csv);
                Check(lines == 503 && written.Length == 504 && written.Any(line => line.EndsWith(",\"Q:\\Photos\\one, two.jpg\",\"Access is denied.\"", StringComparison.Ordinal) || line.EndsWith(",\"Q:\\Photos\\one, two.jpg\",Access is denied.", StringComparison.Ordinal)) &&
                    written.Last().Contains("The disk is full."), $"The CSV file has a line for each file, with its reason ({lines}; {written.Skip(501).FirstOrDefault()}).");
                await ShowErrors("one, two");
                Check(errors.ShownForTest.Count == 1, "A file's name finds the error it is in.");
                for (int i = 0; i < ErrorLog.Kept + 5; i++) ErrorLog.Add("rename", "Error " + i);
                await ShowErrors();
                Check(Kept() == ErrorLog.Kept && errors.ShownForTest.Count == ErrorLog.Kept && errors.ShownForTest.Cast<ErrorSource.Entry>().First().Error.Text == "Error " + (ErrorLog.Kept + 4), $"The newest 1,000 stay ({Kept()}).");
                string half = @"Q:\" + new string('x', 300) + "\uD83D";
                ErrorLog.Add("copy", "Half an emoji", new[] { (half, "In use"), ("Q:\\\uD83D\uDE00", "") });
                var odd = ErrorLog.All()[0];
                Check(odd.Text == "Half an emoji" && odd.Files[0].Path == half.Replace("\uD83D", "<D83D>") && odd.Files[1].Path == "Q:\\\uD83D\uDE00" && Directory.GetFiles(AppData.Sub("ErrorLog"), "*.tmp").Length == 0,
                    "A name that ends in half an emoji is kept, and so is a whole one: " + odd.Text);
                ErrorLog.Add("copy", "Large", Enumerable.Range(0, 500).Select(i => (@"Q:\" + new string('x', 11000) + i, "")));
                await ShowErrors();
                Check(errors.ShownForTest.Count == 1 && Kept() == 1, $"All records together stay small: a very large one takes the place of the older ones ({Kept()} left).");
                Notifications.Clear();
                Toast("Sample message\nSecond line", kind: NoteKind.Done);
                Toast("Sample warning", kind: NoteKind.Problem);
                ShowView("notifications");
                var messages = GetView<LogView>("notifications");
                await messages.Settled();
                Check(messages.ShownForTest.Count == 2 && messages.ShownForTest[0].Title == "Warning" &&
                    messages.ShownForTest[1].Said == "Sample message\nSecond line" && !messages.Days.IsVisible,
                    "Messages open newest first and keep the full text, without a calendar.");
                Toast("Sample latest");
                await messages.Settled();
                Check(messages.ShownForTest.Count == 3 && messages.ShownForTest[0].Result == "Sample latest", "An open list receives new messages.");
                messages.FilterForTest("Second", 0, 0);
                await messages.Settled();
                Check(messages.ShownForTest.Count == 1 && messages.ShownForTest[0].Title == "Done", "Search includes the second line.");
                for (int i = 0; i < 201; i++) Notifications.Add("Test", i.ToString(), NoteKind.Info);
                var recent = Notifications.List();
                Check(recent.Count == 200 && recent[0].Said == "200" && recent[199].Said == "1", "Only the last 200 messages stay.");
                var notificationMenu = new ContextMenu();
                messages.FillMenu(new PageMenu(notificationMenu.Items));
                notificationMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Clear list")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await messages.Settled();
                Check(Notifications.List().Count == 0 && messages.ShownForTest.Count == 0 && Kept() == 1, "Clearing messages leaves error history alone.");
                ShowView("log");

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
            return ok;
        }
    }
}
