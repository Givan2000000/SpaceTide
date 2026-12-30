using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Recover;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>
    /// Takes a finished run back: a move or rename by its journal, what went to the Recycle Bin from the bin.  The same from the
    /// action log and from the page that did it.
    /// </summary>
    internal static partial class UndoRuns
    {
        // The button of the question before it: another word where Undo is the same one as Cancel beside it (French, Italian).
        static string Answer => Words.Get(Words.Get("Undo") == Words.Get("Cancel") ? "Restore" : "Undo");

        static readonly Dictionary<string, MainWindow.WorkSlot> _underWay = new Dictionary<string, MainWindow.WorkSlot>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Asks at once, then waits for the turn: nothing that waits stands still for the answer.  A run that is being taken
        /// back, or waits for it, is not taken back a second time.</summary>
        /// <param name="sure">Asks whether to go on.</param>
        static async Task<int> Once(MainWindow main, string page, string file, string title, Func<Task<bool>> sure, Func<WorkPlaces> places, Func<MainWindow.WorkSlot, Task<int>> run)
        {
            if (_underWay.TryGetValue(file, out var other))
            {
                if (other?.Waiting == true) main.SayWaits(other);
                else main.Toast(string.Format(Words.Get("Undo: {0}"), title) + ". " + Words.Get("Running"));
                return -1;
            }
            _underWay[file] = null;
            try
            {
                if (!await sure()) return -1;
                using var turn = _underWay[file] = main.ScheduleWork(page, string.Format(Words.Get("Undo: {0}"), title), resource: MainWindow.WorkResource.FileChanges, places: places);
                return await turn.Ready ? await run(turn) : -1;
            }
            finally { _underWay.Remove(file); }
        }

        /// <summary>
        /// Puts what a run moved to the Recycle Bin back where it was, as Recover's Restore does: of each name the item
        /// that run moved there, not one that went later. An item whose name is taken now stays in the bin, and is
        /// reported. Only the folders it went back to are read again.
        /// </summary>
        /// <param name="page">The page that asks, for its progress card.</param>
        /// <param name="file">The run's file in the history (<see cref="FileHistory"/>).</param>
        /// <param name="ask">False for the Undo beside the words that say what was just done.</param>
        /// <returns>How many items are back; -1 when nothing was done.</returns>
        internal static async Task<int> Recycled(MainWindow main, string page, string file, DateTime when, string title, Action done = null, bool ask = true)
        {
            int left = ask && await Task.Run(() => FileHistory.ReadRemoval(file, default)) is FileHistory.Removal run ? run.Recycled - run.Restored : 0;
            return await Once(main, page, file, title, () => Task.FromResult(!ask || Dialogs.Confirm(main, Question(ToolList.Count(left, "item", "items"), left), title + "\n" +
                Words.Get("Items return to their original locations. If a name is already in use, that item stays in the Recycle Bin."), Answer)),
                () =>
                {
                    var places = new WorkPlaces();
                    foreach (var item in FileHistory.RecycledItems(file)) places.Writes(item.Path);
                    return places;
                },
                turn => Recycled(main, page, file, when, done, turn));
        }

        /// <summary>The same question for every run: what is still to go back, not what the run did once.</summary>
        static string Question(string items, int count) => count > 0 ? string.Format(Words.Get("Restore {0}?"), items) : Words.Get("Undo this?");

        static async Task<int> Recycled(MainWindow main, string page, string file, DateTime when, Action done, MainWindow.WorkSlot turn)
        {
            List<(string Path, long Size, long At)> items;
            try { items = await Task.Run(() => FileHistory.RecycledItems(file)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                turn.Dispose();
                Dialogs.Failure(main, Words.Get("Some items could not be restored"), ex.Message);
                return -1;
            }
            int back = 0, went = 0;
            var notBack = new List<string>();
            var restored = new List<(string Path, long Size)>();
            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using var stop = new CancellationTokenSource();
            var pause = new WorkPause();
            using (var busy = main.ShowBusy(page, Views.ToolList.Say(items.Count, "Restoring 1 item from the Recycle Bin", "Restoring {0} items from the Recycle Bin"), stop.Cancel, holdsResults: false, pause: pause,
                       about: Words.Get("Restore to the original location. If the name is already in use, the item stays in the Recycle Bin.")))
            using (CopyView.Every(150, () => busy.Update(null, Volatile.Read(ref went) / (double)Math.Max(1, items.Count),
                       string.Format(Words.Get("{0} of {1}"), Volatile.Read(ref went).ToString("N0"), items.Count.ToString("N0")))))
                await Task.Run(() =>
                {
                    long began = when.ToFileTime();
                    foreach (var drive in items.GroupBy(i => Path.GetPathRoot(i.Path), StringComparer.OrdinalIgnoreCase))
                    {
                        if (stop.IsCancellationRequested) break;
                        ILookup<string, RecycleBinList.Item> bin;
                        try { bin = RecycleBinList.ForDrive(drive.Key).Items.ToLookup(item => item.Original, StringComparer.OrdinalIgnoreCase); }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                        {
                            notBack.AddRange(drive.Select(item => item.Path + ": " + ex.Message));
                            continue;
                        }
                        foreach (var (path, size, at) in drive)
                        {
                            pause.Wait(stop.Token);
                            if (stop.IsCancellationRequested) break;
                            Interlocked.Increment(ref went);
                            if (RecycleBinList.OfRun(bin[path], at, began) is not RecycleBinList.Item item) { notBack.Add(path + ": " + Words.Get("its contents are no longer in the Recycle Bin")); continue; }
                            if (!RecycleBinList.PutBack(item, out string why)) { notBack.Add(path + ": " + CopyStatus.Reason(why)); continue; }
                            back++;
                            restored.Add((path, size));
                            folders.Add(Path.GetDirectoryName(item.Note));
                            if (Path.GetDirectoryName(path) is string folder) folders.Add(folder);
                        }
                    }
                    FileHistory.NoteRestored(file, restored);
                    if (back > 0) ShellOps.BinChanged();
                });
            turn.Dispose();   // (what waits behind it goes on while the result is read)
            done?.Invoke();
            string restoredWords = back == 1 ? Words.Get("Restored 1 item") : string.Format(Words.Get("Restored {0} items"), back.ToString("N0"));
            if (stop.IsCancellationRequested) restoredWords = Words.Get("Stopped.") + " " + restoredWords;
            if (back > 0) main.RefreshAfterFileChanges(folders);
            if (notBack.Count > 0) Dialogs.Problems(main, Words.Get("Some items could not be restored"), restoredWords, notBack);
            else if (back > 0 || stop.IsCancellationRequested) main.Toast(restoredWords, kind: NoteKind.Done);
            if (back > 0 && !main.IsClosed) await main.FollowRecycleUndo(file, restored.Select(item => item.Path), page == "dupes");
            return back;
        }

        /// <summary>Gives what a run moved or renamed its old name and place back, by its journal.</summary>
        /// <param name="total">How many files and folders are still to go back.</param>
        /// <param name="folders">How many of them are folders; -1 when that is not known.</param>
        /// <param name="journal">The run's journal (<see cref="OrganizeRun.LogFolder"/>).</param>
        /// <returns>How many items are back; -1 when nothing was done.</returns>
        /// <param name="ask">As with <see cref="Recycled"/>.</param>
        internal static Task<int> Moved(MainWindow main, string page, string journal, string title, int total, Action done = null, int folders = -1, bool ask = true)
        {
            Way[] ways = null;
            var journals = new[] { journal };
            return Once(main, page, journal, title,
                async () => (ways = await Agree(main, journals, title, total, folders, ask)) != null,
                () => OrganizeRun.Places(Way.Files(journal, ways[0].Steps)),
                async turn =>
                {
                    // the answer may have taken a while, and so may what went ahead of it
                    if ((ask || turn.Waited) && (ways = await Agree(main, journals, title, total, folders, ask, ways)) == null) return -1;
                    return await Moved(main, page, journal, ways[0].Steps, total, done, turn, folders);
                });
        }

        static async Task<int> Moved(MainWindow main, string page, string journal, OrganizeRun.WayBack way, int total, Action done, MainWindow.WorkSlot turn, int folders)
        {
            var files = Way.Files(journal, way);
            int steps = way?.Steps ?? total;
            using var stop = new CancellationTokenSource();
            var pause = new WorkPause();
            // (stopped, the journal keeps what is not back yet, for another Undo)
            using var busy = main.ShowBusy(page, Words.Get("Putting items back…"), stop.Cancel, holdsResults: false, pause: pause, about: Words.Get("Each item gets its original name and location back. SpaceTide reports any it skips."));
            var progress = new OrganizeRun.Progress();
            List<string> problems = null;
            int back = 0;
            using (CopyView.Every(150, () =>
            {
                int went = Volatile.Read(ref progress.Done) + Volatile.Read(ref progress.Failed);
                busy.Update(null, steps > 0 ? went / (double)steps : -1,
                    (steps > 0 ? string.Format(Words.Get("{0} of {1}"), went.ToString("N0"), steps.ToString("N0")) : went.ToString("N0")) + "\n" + progress.Current);
            }))
                try
                {
                    back = await Task.Run(() =>
                    {
                        foreach (string file in files) FolderWatch.LetGo(OrganizeRun.FoldersNow(file));
                        return WorkPause.Run(pause, () => way == null ? OrganizeRun.Undo(journal, progress, stop.Token, out problems) : OrganizeRun.Undo(way, progress, stop.Token, out problems));
                    });
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                catch (Exception ex) { problems = new List<string> { ex.Message }; }
            busy.Dispose();
            turn.Dispose();
            done?.Invoke();
            // If stopped halfway through a mixed batch, the count alone cannot tell us which came back.
            string restored = folders < 0 || back < total && folders > 0 && folders < total
                ? ToolList.Count(back, "item", "items") : ToolList.Items(back, Math.Min(back, folders));
            if (back > 0) main.RefreshAfterFileChanges(progress.Folders());   // the folders it changed, not every location
            foreach (string file in files)
                if ((file == journal ? back > 0 || progress.AlreadyBack > 0 : !File.Exists(file)) && !main.IsClosed)
                    await main.FollowMoveUndo(file, progress.PutBack.Values.Where(path => path != null));
            int stayed = way == null || problems == null ? 0 : problems.RemoveAll(new HashSet<string>(way.Problems).Contains);   // (said before it began)
            if (problems != null && problems.Count > 0)
                Dialogs.UndoProblems(main, back, progress.AlreadyBack, problems.ConvertAll(CopyStatus.Reason));
            else if (progress.AlreadyBack > 0) main.Toast(string.Format(Words.Get("Restored {0}. {1} already in place."), back.ToString("N0"), progress.AlreadyBack.ToString("N0")), kind: NoteKind.Done);
            else if (stop.IsCancellationRequested) main.Toast(Words.Get("Stopped.") + (back > 0 ? " " + string.Format(Words.Get("{0} restored"), restored) : ""));
            else if (stayed > 0) main.Toast(string.Format(Words.Get("{0} restored, {1} left"), restored, stayed.ToString("N0")), kind: NoteKind.Done);
            else main.Toast(back > 0 ? string.Format(Words.Get("{0} restored"), restored) : Words.Get("Undo completed"), kind: NoteKind.Done);
            return back;
        }
    }
}
