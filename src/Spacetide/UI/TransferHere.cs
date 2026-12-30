using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>
    /// Files pasted or dropped into a folder that SpaceTide shows, copied or moved by SpaceTide itself.  It starts with the click and
    /// goes on in the status line, where its card can be opened: the page stays free, and several can run side by side.  Names that
    /// are taken are asked about one by one while the rest goes on, as in File Explorer's copy window.
    /// </summary>
    static class TransferHere
    {
        // (two transfers never ask at once)
        static readonly SemaphoreSlim Asking = new SemaphoreSlim(1);

        /// <param name="page">Where it was asked for: its card opens there.</param>
        /// <param name="landed">Told the names of what came into the folder, before its lists are read again.</param>
        /// <returns>All of it is where it was to go.</returns>
        internal static async Task<bool> Run(MainWindow main, string page, string[] picked, string folder, bool move, Action<List<string>> landed = null)
        {
            string[] paths = TransferWindow.TransferSources(picked);
            string target = ShellIntegration.TransferPath(folder, destination: true);
            if (paths == null || target == null)
            {
                main.Toast(Words.Get("An item changed. Select it again."), kind: NoteKind.Problem);
                return false;
            }
            // What is there already stays as it is, and what another transfer takes there is not sent a second time.
            if (move) paths = CopyPlan.Elsewhere(paths, target);
            bool sent = paths.Length > 0;
            paths = OnTheirWay.Rest(paths, target, out _, move);
            if (paths.Length == 0)
            {
                if (sent) main.Toast(Words.Get("These files are already being copied or moved there."));
                return false;
            }

            bool verify = move ? Settings.Current.VerifyMoves : Settings.Current.PasteVerify, wait = Settings.Current.CopyWaitForDrive;
            bool recordUndo = move && Settings.Current.KeepMoveUndo, skipFlush = move && !verify && Settings.Current.SkipMoveFlush;
            string title = string.Format(Words.Get(move ? "Move to {0}" : "Copy to {0}"), ExploreView.ShortName(target)) + ": " + (paths.Length == 1 ? NameText.Shorter(FileTree.NameIn(paths[0]), 40) : ToolList.Picked(paths.Length, -1));
            using var stop = new CancellationTokenSource();
            using var going = OnTheirWay.Publish(paths, target, new WindowInteropHelper(main).Handle, move);
            var ahead = new CopyReadAhead();
            var pause = new WorkPause();
            var progress = new CopyProgress();
            var watch = Stopwatch.StartNew();
            CopyPlan plan = null;
            CopyResult result = null;
            CopyItems items = null;
            HashSet<string> changed = null;
            string problem = null, details = null;
            try
            {
                using var turn = main.ScheduleWork(page, title, stop.Token, "transfer", MainWindow.WorkResource.FileChanges, places: () => Places(paths, target, move), pause: pause);
                if (!await turn.Ready) return false;
                if (move) FolderWatch.LetGo(paths);
                else if (verify || wait) ahead.Schedule(paths, target, paste: true);   // (large files are read while the copy is prepared)
                using var busy = main.ShowBusy(page, Words.Get(move ? "Moving" : "Copying"), stop.Cancel, holdsResults: false, pause: pause, row: title, minimized: true);
                using var arriving = main.Arriving(target, busy, title);
                busy.VerifyAfter.Begin(progress, move, verify);
                long listed = 0, size = 0;
                BusyItem[] rows = null;
                Dictionary<int, long> writing = null;
                void ShowRows()
                {
                    CopyView.ShowItems(rows, items, progress, move, writing ??= new Dictionary<int, long>());
                    busy.ItemsShown();
                }
                int ticks = 0;
                var recent = new CopyStatus.Recent();
                using (CopyView.Every(150, () =>
                {
                    busy.VerifyAfter.Refresh();
                    if (Volatile.Read(ref plan) is not { } ready)
                    {
                        long files = Interlocked.Read(ref listed);
                        if (files > 0) busy.Update(null, -1, ToolList.Count(files, "file", "files") + ", " + Format.Bytes(Interlocked.Read(ref size)));
                        return;
                    }
                    if (rows == null && Volatile.Read(ref items) != null)
                    {
                        rows = Rows(ready, paths);
                        busy.ShowItems(rows, (row, hold) => { items.Set(row.Index, hold ? CopyItems.Held : CopyItems.Going); ShowRows(); },
                            row => { items.Set(row.Index, CopyItems.Off); ShowRows(); });
                    }
                    var sample = CopyStatus.Read(ready, progress, watch.Elapsed - pause.Held, recent);
                    string at = progress.Folder();
                    // (nobody sees the items' lines while the card is in the status line)
                    if (rows != null && (busy.IsVisible || items.Any) && ticks++ % 2 == 0) ShowRows();
                    busy.Update(sample.Title, sample.Fraction, at == null ? sample.Count : sample.Count + "\n" + at, sample.Speed, progress.Phase == 1 ? sample.Rate : 0);
                }))
                    (result, changed) = await Task.Run(() => StuckCalls.Guard(stop.Token, _ =>
                    {
                        if (!Directory.Exists(target)) throw new DirectoryNotFoundException(string.Format(Words.Get("Could not open {0}"), target));
                        var ready = CopyPlan.Make(paths, target, CopyClash.Review, Environment.ProcessorCount, stop.Token,
                            (files, bytes) => { Interlocked.Exchange(ref listed, files); Interlocked.Exchange(ref size, bytes); }, move, duplicateInPlace: !move);
                        if (CopyRun.NoRoom(ready) is string room) throw new IOException(room);
                        stop.Token.ThrowIfCancellationRequested();
                        // (as chosen until now: its box can be clicked before the copy begins)
                        if (!move) verify = progress.ToBeChecked;
                        bool each = move ? verify : progress.ChecksEach(ready.Replaced != 0);
                        if (ready.Replaced == 0) ready.Clash = CopyClash.Skip;
                        bool prepared = ahead.Stop();
                        var options = new CopyOptions
                        {
                            Move = move, RecordUndo = recordUndo, Verify = each, SkipMoveVerification = move && !verify, SkipMoveFlush = skipFlush,
                            SourcePrepared = prepared, FileLimit = Settings.Current.CopyThreads, AllowWriteBehind = !move && !verify && !wait, NameAtOnce = !verify && !wait,
                            WaitForDrive = wait, Pause = pause
                        };
                        if (paths.Length > 1) options.Items = new CopyItems(ready, paths);
                        if (ready.Clash == CopyClash.Review) options.Review = (item, token) => Ask(main, item, token);
                        watch.Restart();
                        Volatile.Write(ref items, options.Items);
                        Volatile.Write(ref plan, ready);
                        var done = WorkPause.Run(pause, () => CopyRun.Run(ready, options, stop.Token, progress));
                        CopyHistory.Record(done, paths, ready.Target, page == "commander" ? page : "explore", CopyHistory.Replaced(ready), watch.Elapsed - pause.Held);
                        return (done, ready.ChangedFolders(done));
                    }));
                if (arriving != null) arriving.Whole = result.ErrorCount == 0 && Whole(result);
            }
            // (stopped by a drive that no longer answers, some of it is there)
            catch (OperationCanceledException) when (stop.IsCancellationRequested && (plan == null || progress.Bytes() == 0))
            {
                if (!main.IsClosed) main.Toast(Nothing(move), kind: NoteKind.Info);
            }
            catch (Exception ex)
            {
                bool refused = plan == null && (ex is IOException || ex is UnauthorizedAccessException);
                problem = refused ? Words.Get(move ? "This cannot be moved" : "This cannot be copied") : Words.Get(move ? "The move was interrupted" : "The copy was interrupted");
                details = CopyStatus.Sentence(ex.Message);
            }
            finally { ahead.Stop(); }
            if (main.IsClosed) return false;
            if (move) MovedAway.Look(main);
            if (changed?.Count > 0 && result != null && landed != null && plan.Landed(result) is { Count: > 0 } names) landed(names);
            if (changed?.Count > 0) main.RefreshAfterFileChanges(changed);
            else if (problem != null && plan != null) main.RefreshAfterFileChanges(paths.Append(target));   // (how far it got is not known)
            if (result == null)
            {
                if (problem != null) Dialogs.Failure(main, problem, details);
                return false;
            }
            if (result.Unconfirmed != null) _ = CopyView.ConfirmWrites(main, result.Unconfirmed, result.DiskSenders);
            // What only an administrator may do is asked for, and then done by the program that pastes.
            if (result.ErrorCount > 0 && await Task.Run(() => plan.Locked(result)) is { } locked && PasteHere.CanAsk(paths, target) &&
                await PasteHere.AsAdministrator(main, items == null ? paths : paths.Where((path, k) => items.State(k) != CopyItems.Off).ToArray(), target, move, locked, verify, landed, plan.Rest((d, part, i) => items?.StateOf(d, part, i) == CopyItems.Off, settled: true)) is { } whole)
                return whole && result.Skipped + result.TakenOff == 0;   // (those it is not asked to do)
            Tell(main, page, result, watch.Elapsed - pause.Held);
            return Whole(result);
        }

        static bool Whole(CopyResult result) => !result.Stopped && result.Failed + result.Skipped + result.Kept + result.TakenOff == 0;

        static string Nothing(bool move) => Words.Get(move ? "Stopped. Nothing was moved." : "Stopped. Nothing was copied.");

        /// <summary>How it went: a line that goes by itself, with Undo for a move; what did not work stays until it was read.</summary>
        static void Tell(MainWindow main, string page, CopyResult result, TimeSpan took)
        {
            var (summary, details) = CopyStatus.Describe(result, took);
            Keep(page == "commander" ? page : "copy", summary, result.Errors, result.ErrorCount);
            if (result.Stopped && result.Files + result.Moved + result.Removed + result.FoldersMoved + result.Skipped + result.TakenOff == 0) summary = Nothing(result.Move);
            string journal = result.UndoKey == null ? null : Path.Combine(OrganizeRun.LogFolder, result.UndoKey + ".log");
            void Undo() => _ = PutBack(main, page, journal);
            if (result.Files + result.Moved + result.FoldersMoved > 0) main.PassUndo();
            if (!string.IsNullOrEmpty(details))
            {
                if (journal == null) Dialogs.Info(main, summary, details, review: true);
                else if (Dialogs.Choose(main, summary, details, new[] { Words.Get("Undo"), Words.Get("OK") }, primaryIndex: 1) == 0) Undo();
            }
            else main.Toast(summary, journal == null ? null : Words.Get("Undo"), journal == null ? null : Undo, kind: result.Stopped ? NoteKind.Info : NoteKind.Done);
        }

        /// <summary>What a transfer could not do goes into the error log: each file, with the reason in a line under it.</summary>
        internal static void Keep(string page, string said, List<string> files, long count = 0)
        {
            if (files.Count == 0) return;
            ErrorLog.Add(page, said, files.Select(file =>
            {
                int line = file.IndexOf('\n');
                return line < 0 ? (file, "") : (file.Substring(0, line), CopyStatus.Sentence(file.Substring(line + 1)));
            }), count);
        }

        static async Task PutBack(MainWindow main, string page, string journal)
        {
            var run = await Task.Run(() => OrganizeRun.ReadHistoryRun(journal));
            if (run != null && !main.IsClosed)
                await UndoRuns.Moved(main, page, journal, LogView.TitleOf(run), run.Files + run.Folders - run.Restored, folders: run.RemainingFolders, ask: false);
        }

#if TESTS
        /// <summary>For the checks: the answer, in place of the question.</summary>
        internal static Func<CopyConflict, ConflictChoice> Answer;
#endif

        /// <summary>Which of two files with one name stays: asked over the window, or by itself while that is in the tray.</summary>
        static ConflictChoice Ask(MainWindow main, CopyConflict item, CancellationToken token)
        {
#if TESTS
            if (Answer != null) return Answer(item);
#endif
            try { Asking.Wait(token); }
            catch (OperationCanceledException) { return ConflictChoice.Cancel; }
            try
            {
                return main.Dispatcher.Invoke(() => main.IsClosed ? ConflictChoice.Cancel
                    : PasteConflict.Show(main.IsVisible ? new WindowInteropHelper(main).Handle : IntPtr.Zero, item, false, token));
            }
            finally { Asking.Release(); }
        }

        static BusyItem[] Rows(CopyPlan plan, string[] paths)
        {
            var folders = plan.PickedFolders();
            var rows = new BusyItem[paths.Length];
            for (int i = 0; i < rows.Length; i++) rows[i] = new BusyItem(i, FileTree.NameIn(paths[i]), paths[i], folders.Contains(paths[i]));
            return rows;
        }

        /// <summary>What it reads and writes, for the order of the tasks (asked in the background, and only when there is another one).</summary>
        static WorkPlaces Places(string[] paths, string target, bool move)
        {
            var batch = Array.ConvertAll(paths, path => new CopyView.Item(path, Directory.Exists(path), -1));
            // (into the folder it is in: the copies get numbers, which nobody knows yet)
            return CopyView.Places(batch, target, move, numbered: !move && CopyPlan.Elsewhere(paths, target).Length < paths.Length);
        }
    }
}
