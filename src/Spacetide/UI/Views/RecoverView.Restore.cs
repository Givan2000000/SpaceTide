using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Giving files back: from the drive's own records into a folder on another drive, or out of the Recycle Bin to where they were.
    public partial class RecoverView
    {
        /// <summary>What the main button acts on: the marked files, or, with none marked, the complete files listed (the partial ones, where only those are listed).</summary>
        List<RecoverRow> RowsToRestore()
        {
            if (ShowBin.IsChecked == true)
                return _binMarks.Count > 0 ? MarkedItems().Select(marked => RowOfItem(marked.Source, marked.Item)).ToList() : _shown.Cast<RecoverRow>().ToList();
            if (_sources.Any(source => source.Marked > 0))
                return _sources.Where(source => source.Marked > 0).SelectMany(source => source.MarkedKeys().Select(key => RowAt(source, key))).ToList();
            bool part = StatePart.IsChecked == true;
            var rows = new List<RecoverRow>();
            for (int i = 0; i < _listing.Entries.Length; i++)
            {
                int source = (int)(_listing.Entries[i] >> 32), key = (int)_listing.Entries[i];
                if (source == Loose) continue;
                var state = _listing.Sources[source].StateOf(key);
                if (part ? state == RecoverState.Partly : RecoverStates.Complete(state)) rows.Add(RowAt(_listing.Sources[source], key));
            }
            return rows;
        }

        void Restore_Click(object sender, RoutedEventArgs e)
        {
            if (RestoreBtn.IsEnabled) Restore(RowsToRestore());
        }

        async void Restore(List<RecoverRow> rows)
        {
            if (_demo || RestoreRefused() != null) return;
            if (ShowBin.IsChecked == true)
            {
                _work = PutBack(rows);
                UpdateBar();
                await _work;
                UpdateWriteHold();
                UpdateBar();
                return;
            }
            if (!HasSearch) return;
            rows = rows.Where(r => r.OfDrive && !RecoverStates.Saved(r.State)).ToList();
            if (rows.Count == 0) return;
            // what is there only in part is saved when it was asked for: by marking it, or from the list of partial files
            bool inPart = rows.Any(r => r.State == RecoverState.Partly) || _sources.Any(source => source.Marked > 0) || List.SelectedItems.Count > 0;
            var owner = Window.GetWindow(this);
            string folder = RestoreToDialog.Ask(owner, OrderOf(rows));
            if (folder == null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var restoring = BetweenChecks(() => RestoreRows(rows, folder, inPart));
            _work = restoring;
            UpdateBar();
            var done = await restoring;
            UpdateWriteHold();
            if (!_main.IsClosed && done.WrittenFolders.Count > 0) _main.RefreshAfterFileChanges(done.WrittenFolders);
            if (_detached) return;
            foreach (var row in rows)
                if (RecoverStates.Saved(row.State)) row.Source.SetMark(row.Key, false);
            if (done.FirstPath != null)
            {
                List.UnselectAll();
                DropSaved();
                _looking = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                var token = _looking.Token;
                _saved = new SavedFiles(_main, rows.Where(row => RecoverStates.Saved(row.State)).ToList(), done.Restored, done.InPart, folder, clock.Elapsed, row => LookOf(row, token), () => { DropSaved(); UpdateBar(); });
            }
            _columns.ContentChanged();
            ShowMarks();
            if (done.Restored + done.InPart > 0)
                _main.Toast((done.Restored == 1 ? string.Format(Words.Get("Restored 1 file ({0}) to {1}"), Format.Bytes(done.Bytes), folder)
                             : done.Restored > 0 ? string.Format(Words.Get("Restored {0} files ({1}) to {2}"), done.Restored.ToString("N0"), Format.Bytes(done.Bytes), folder)
                             : string.Format(Words.Get("Saved to {0}"), folder)) +
                            (done.InPart > 0 ? (done.Restored > 0 ? "; " : ": ") + (done.InPart == 1
                                ? string.Format(Words.Get("saved 1 partial file in \"{0}\""), Recovery.NotCompleteFolder)
                                : string.Format(Words.Get("saved {0} partial files in \"{1}\""), done.InPart.ToString("N0"), Recovery.NotCompleteFolder)) : ""), kind: NoteKind.Done);
            if (done.Problems.Count > 0) ErrorLog.Add("recover", Words.Get("Some files were not restored"), done.Problems);
            if (done.Erased + done.Broken + done.NotWhole + done.Failed > 0)
                Dialogs.Info(owner, done.Restored + done.InPart > 0 ? Words.Get("Some files were not restored") : Words.Get("Nothing was restored"),
                    (done.Erased > 0 ? string.Format(Words.Get("{0} had already been erased."), done.Erased.ToString("N0")) + "\n" : "") +
                    (done.Broken > 0 ? string.Format(Words.Get("{0} overwritten."), done.Broken.ToString("N0")) + "\n" : "") +
                    (done.NotWhole > 0 ? string.Format(Words.Get("{0} can be partly recovered. Mark such files to save what remains."), done.NotWhole.ToString("N0")) + "\n" : "") +
                    (done.Failed > 0 ? string.Format(Words.Get("{0} could not be read or written ({1})."), done.Failed.ToString("N0"), done.FirstFailure) + "\n" : "") +
                    "\n" + Words.Get("No copies were saved for these items."));
        }

        RestoreToDialog.Order OrderOf(List<RecoverRow> rows) => new RestoreToDialog.Order
        {
            Files = rows.Count, InPart = rows.Count(row => row.State == RecoverState.Partly), Bytes = rows.Sum(row => row.Bytes),
            From = _sources.Select(source => source.Volume.Root).ToArray(), IsFrom = IsSourceDrive,
        };

        /// <summary>Checks that run make way for what was asked for, and carry on after it: paused if they were, and with the files picked by hand.</summary>
        async Task<T> BetweenChecks<T>(Func<Task<T>> work)
        {
            bool ran = !_checkTask.IsCompleted, automatic = _automaticChecks, held = _checkPause?.Paused == true;
            var picked = _sources.Select(source => (Source: source, Keys: source.PriorityChecks.Concat(automatic ? Enumerable.Empty<int>() : source.Checking).ToArray())).ToList();
            if (ran)
            {
                StopChecks();
                try { await _checkTask; }
                catch (OperationCanceledException) { }
            }
            var done = await work();
            if (ran && !_detached)
            {
                _automaticChecks = automatic;
                foreach (var (source, keys) in picked)
                {
                    if (source.Search == null) continue;
                    foreach (int key in keys) source.PriorityChecks.Enqueue(key);
                    if (automatic || keys.Length > 0) StartSourceChecks(source);
                }
                if (held && !_checkTask.IsCompleted) _checkPause.Set(true);
            }
            return done;
        }

        sealed class Restoring
        {
            public int Restored, InPart, Erased, Broken, NotWhole, Failed;
            public long Bytes;
            public string FirstPath, FirstFailure;
            public readonly List<(string, string)> Problems = new List<(string, string)>();
            public readonly HashSet<string> WrittenFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Writes the rows' files into <paramref name="folder"/> one after another, with the progress on
        /// screen and a way to stop; each row then says what became of its file.  <paramref name="inPart"/>: of a
        /// file that is no longer whole, what is left is written too - into a folder of its own.</summary>
#if TESTS
        List<string> _partsSeen;        // (the page's own check: each file restored, the pieces it was shown in, and how far its bar was filled)
#endif

        async Task<Restoring> RestoreRows(List<RecoverRow> rows, string folder, bool inPart)
        {
            if (IsSourceDrive(folder))
                return new Restoring { Failed = rows.Count, FirstFailure = Words.Get("Choose a destination outside the selected source drives.") };
            using var history = Actions.History("Recover");
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            var done = new Restoring();
            using var turn = _main.ScheduleWork("recover", ToolList.Say(rows.Count, "Restore 1 file", "Restore {0} files"), cts.Token, resource: MainWindow.WorkResource.FileChanges);
            if (!await turn.Ready || cts.IsCancellationRequested) return done;
            long total = Math.Max(1, rows.Sum(r => r.Bytes)), bytesDone = 0;
            int count = rows.Count;
            var pause = history.Pause = new WorkPause();
            using var busy = _main.ShowBusy("recover", string.Format(Words.Get(rows.Count == 1 ? "Restoring 1 file to {1}" : "Restoring {0} files to {1}"), rows.Count.ToString("N0"), folder), () => cts.Cancel(), holdsResults: false, pause: pause,
                about: Words.Get("Each file is read from the drive it was deleted from and written to the folder you chose. Nothing is written to that drive."));
            // a new search would replace the rows that say what became of each file
            busy.Holds(ClearList, ScanActions, RestoreHold);
            Locations.IsEnabled = false;
            var pictures = CameBack.For(rows, _main.ActualHeight < 760 ? 90 : 130);
            if (pictures != null) busy.Shows(pictures);
            // several are listed on the card, each to be held back or taken off while the others go on
            BusyItem[] items = null;
            void Waits(BusyItem item) => item.Show(Words.Get("Waiting"), "", -1, false);
            if (rows.Count > 1)
            {
                items = rows.Select((row, i) => new BusyItem(i, row.Name, row.Name, false)).ToArray();
                foreach (var item in items) Waits(item);
                busy.ShowItems(items, (item, hold) =>
                {
                    if (hold) item.Show(Words.Get("Paused"), "Held", -1, false); else Waits(item);
                    busy.ItemsShown();
                }, item =>
                {
                    item.Show(Words.Get("Removed"), "Off", -1, true);
                    total = Math.Max(1, total - rows[item.Index].Bytes);
                    count--;
                    busy.ItemsShown();
                });
            }
            try
            {
                var held = new List<int>();
                for (int i = 0; i < rows.Count && !cts.IsCancellationRequested; i++)
                    if (items?[i].Held == true) held.Add(i);
                    else if (items?[i].Finished != true) await Write(i);
                // what was held back, once the rest is done
                while (held.Count > 0 && !cts.IsCancellationRequested)
                {
                    int next = held.FindIndex(i => !items[i].Held);
                    if (next < 0) { await Task.Delay(100); continue; }
                    int at = held[next];
                    held.RemoveAt(next);
                    if (!items[at].Finished) await Write(at);
                }

                async Task Write(int place)
                {
                    var row = rows[place];
                    var item = items?[place];
                    item?.Show(Words.Get("Restoring"), "", 0, false, committed: true);
                    string overall = string.Format(Words.Get("{0} of {1} restored, working on {2}"), done.Restored.ToString("N0"), count.ToString("N0"), row.Name);
                    busy.Update(null, bytesDone / (double)total, overall);
                    Recovery.Outcome o;
                    // The file as a bar: the pieces it lies in on the drive, one beside the other, each filled in as it
                    // is read and written; a stretch of it that is another file's now stays marked, and blank.
                    var bar = busy.Bar;
                    long size = Math.Max(1, row.Bytes), before = bytesDone, drawn = 0;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    bool holes = false;
                    Task lastDraw = Task.CompletedTask;
                    Action<long> wrote = bytes =>
                    {
                        // (after each megabyte written: the copy waits, open, while the restore is paused)
                        pause.Wait(cts.Token);
                        cts.Token.ThrowIfCancellationRequested();
                        // (told for every megabyte written: drawn twenty times a second, and at its end)
                        long now = clock.ElapsedMilliseconds;
                        if (bytes >= 0 && bytes < size && now - Interlocked.Read(ref drawn) < 50) return;
                        Interlocked.Exchange(ref drawn, now);
                        lastDraw = Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (bytes < 0) { busy.BarSays(string.Format(Words.Get("{0}: written, now reading the copy back"), row.Name)); return; }
                            double share = Math.Min(1, bytes / (double)size);
                            bar.Fill(share);
                            busy.BarSays((bar.Pieces > 1 ? string.Format(Words.Get("{0} of {1} (piece {2} of {3})"), Format.Bytes(Math.Min(bytes, size)), row.SizeText, bar.PieceAt(share), bar.Pieces)
                                                          : string.Format(Words.Get("{0} of {1}"), Format.Bytes(Math.Min(bytes, size)), row.SizeText)) +
                                         (holes ? ". " + Words.Get("The marked parts could not be recovered.") : ""));
                            item?.Show(Format.Done(share), "", share, false, committed: true);
                            busy.Update(null, Math.Min(1, (before + Math.Min(bytes, size)) / (double)total), overall);
                        })).Task;
                    };
                    try
                    {
                        var found = row.Source.Search;
                        var free = row.Source.Free;
                        ClusterRead read = (cluster, count, into) =>
                        {
                            cts.Token.ThrowIfCancellationRequested();
                            return found.Read(cluster, count, into);
                        };
                        // (what a check of it found: when the drive gives the same bytes again, the file is not weighed a second time)
                        row.Source.Outcomes.TryGetValue(row.Key, out var known);
                        o = await Task.Run(() =>
                        {
                            pause.Wait(cts.Token);
                            cts.Token.ThrowIfCancellationRequested();
                            long[] pieces = { size }, gone = null;
                            if (row.File >= 0) Recovery.LayOf(found.Files, row.File, found.ClusterSize, found.InUse, out pieces, out gone);
                            else if (row.Found >= 0) pieces = free.PieceBytes(row.Found);
                            if (known?.Proof == Proof.RestorePoint) gone = null;
                            else if (known?.Proof == Proof.Partly && known.Unreadable > 0) gone = known.Unavailable;
                            holes = gone != null && gone.Length > 0;
                            lastDraw = Dispatcher.BeginInvoke(new Action(() =>
                            {
                                bar.Show(pieces, gone);
                                busy.BarSays(bar.Pieces > 1 ? string.Format(Words.Get("{0} is fragmented ({1} fragments)"), row.Name, bar.Pieces) : row.Name);
                            })).Task;
                            return WriteTo(folder, row, found, free, read, inPart, wrote, known);
                        });
                    }
                    catch (OperationCanceledException)
                    {
                        if (item != null) Waits(item);
                        return;
                    }
                    // an error nobody thought of counts against this one file: the others picked are still restored
                    catch (Exception ex)
                    {
                        App.WriteCrash("restore", ex);
                        o = new Recovery.Outcome { Proof = Proof.NotRead, What = ex.Message };
                    }
                    // A small file can finish before its queued progress reaches the screen.
                    finally { await lastDraw; }
#if TESTS
                    _partsSeen?.Add($"{row.Name}|{bar.Pieces}|{bar.Filled:0.00}");
#endif
                    bytesDone += row.Bytes;
                    row.Source.RememberRestore(row, o);
                    if (o.Path != null)
                    {
                        done.WrittenFolders.Add(FileTree.FolderOf(o.Path));
                        history.Record(o.Proof == Proof.Partly ? "Saved partial file" : "Restored", o.Path, o.Bytes);
                        if (o.Proof == Proof.Partly) done.InPart++;
                        else
                        {
                            done.Restored++;
                            done.Bytes += o.Bytes;
                        }
                        // (the folder shown afterwards is that of a complete file, when there is one)
                        if (done.FirstPath == null || (o.Proof != Proof.Partly && done.Restored == 1)) done.FirstPath = o.Path;
                        Tell(one => one.Set(o.Proof == Proof.Partly ? RecoverState.SavedInPart : RecoverState.Restored, WrittenTip(o), o.Share));
                        pictures?.Add(row);
                    }
                    else
                    {
                        if (o.Proof == Proof.Erased) done.Erased++;
                        else if (o.Proof == Proof.Broken) done.Broken++;
                        else if (o.Proof == Proof.Partly) done.NotWhole++;
                        else
                        {
                            done.Failed++;
                            done.FirstFailure = done.FirstFailure ?? o.What;
                            done.Problems.Add((row.Path, o.What));
                        }
                        Tell(one => Said(one, o));
                    }
                    item?.Show(row.StateText, o.Path != null ? "Done" : "Failed", -1, true);
                    busy.ItemsShown();

                    // (the list may have been filtered or sorted since: then another row stands for the file on screen)
                    void Tell(Action<RecoverRow> say)
                    {
                        say(row);
                        if (_listedRows.TryGetValue((row.Source, row.Key), out var listed) && listed != row) say(listed);
                    }
                }
            }
            finally
            {
                busy.Dispose();
                Locations.IsEnabled = true;
            }
            return done;
        }

        static Recovery.Outcome WriteTo(string folder, RecoverRow row, DeletedSearch found, FreeSpace free, ClusterRead read, bool inPart, Action<long> wrote, Recovery.Outcome known) =>
            row.File >= 0 ? Recovery.Restore(found.Files, row.File, found.ClusterSize, read, folder, inPart, found.InUse, found.Points, wrote, known)
            : row.Found >= 0 ? Recovery.RestoreFound(free, row.Found, found.Files.Root, found.ClusterSize, folder, wrote)
                             : Recovery.RestoreGone(found.Files, row.Deletion, found.Points, found.ClusterSize, folder, wrote);

        async Task PutBack(List<RecoverRow> rows)
        {
            rows = rows.Where(r => r.State == RecoverState.InBin).ToList();
            if (rows.Count == 0) return;
            var owner = Window.GetWindow(this);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            using var turn = _main.ScheduleWork("recover", ToolList.Say(rows.Count, "Restore 1 item from the Recycle Bin", "Restore {0} items from the Recycle Bin"), stop.Token,
                resource: MainWindow.WorkResource.FileChanges);
            if (!await turn.Ready || stop.IsCancellationRequested) return;
            // A name in use where an item was asks once, for all of them: Keep both brings those back beside what is there
            // now with a number added (as Windows and Paste do), Skip leaves them in the Recycle Bin.
            var taken = await Task.Run(() => rows.Where(r => System.IO.File.Exists(r.BinItem.Original) || System.IO.Directory.Exists(r.BinItem.Original)).ToList());
            if (stop.IsCancellationRequested) return;
            bool keepBoth = false;
            if (taken.Count > 0)
            {
                string home = System.IO.Path.GetDirectoryName(taken[0].BinItem.Original), name = System.IO.Path.GetFileName(taken[0].BinItem.Original);
                string example = Core.Copy.CopyPlan.CopyName(home, name, taken[0].BinItem.IsFolder);
                int answer = rows.Count == 1
                    ? Dialogs.Choose(owner, string.Format(Words.Get("An item named “{0}” already exists"), name),
                        string.Format(Words.Get("Keep both to restore it as “{0}”, or skip to leave it in the Recycle Bin."), example),
                        new[] { Words.Get("Keep both"), Words.Get("Skip") })
                    : Dialogs.Choose(owner, string.Format(Words.Get("Restore {0} items from the Recycle Bin?"), rows.Count.ToString("N0")),
                        Words.Get("Items return to their original locations.") + " " + (taken.Count == 1
                            ? string.Format(Words.Get("1 of them has a name already in use where it was. Keep both to restore it as “{0}”, or skip to leave it in the Recycle Bin."), example)
                            : string.Format(Words.Get("{0} of them have names already in use where they were. Keep both to restore those with a number added, such as “{1}”, or skip to leave them in the Recycle Bin."),
                                taken.Count.ToString("N0"), example)),
                        new[] { Words.Get("Keep both"), Words.Get("Skip"), Words.Get("Cancel") });
                if (answer != 0 && answer != 1) return;
                keepBoth = answer == 0;
                if (!keepBoth) rows = rows.Except(taken).ToList();
                if (rows.Count == 0) return;
            }
            else if (rows.Count > 1 && !Dialogs.Confirm(owner, string.Format(Words.Get("Restore {0} items from the Recycle Bin?"), rows.Count.ToString("N0")),
                    Words.Get("Items return to their original locations. If a name is already in use, that item stays in the Recycle Bin."), Words.Get("Restore")))
                return;
            using var history = Actions.History("Recover");
            int back = 0;
            var notBack = new List<string>();
            var failed = new List<(string, string)>();
            var restored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pause = history.Pause = new WorkPause();
            using (var busy = _main.ShowBusy("recover", ToolList.Say(rows.Count, "Restoring 1 item from the Recycle Bin", "Restoring {0} items from the Recycle Bin"), stop.Cancel, holdsResults: false, pause: pause,
                about: keepBoth ? Words.Get("Restore to the original location. If the name is already in use, the item comes back with a number added.")
                    : Words.Get("Restore to the original location. If the name is already in use, the item stays in the Recycle Bin.")).Holds(ClearList, ScanActions, RestoreHold))
                await Task.Run(() =>
                {
                    foreach (var row in rows)
                    {
                        pause.Wait(stop.Token);
                        if (stop.IsCancellationRequested) break;
                        if (RecycleBinList.PutBack(row.BinItem, keepBoth, out string at, out string why))
                        {
                            history.Record(FileHistory.Restored, at, row.BinItem.Size);
                            restored.Add(at);
                            if (row.BinItem.Note != null) restored.Add(row.BinItem.Note);
                            back++;
                        }
                        else
                        {
                            notBack.Add(row.Name + ": " + Words.Get(why));
                            failed.Add((row.BinItem.Original, Words.Get(why)));
                        }
                    }
                    if (back > 0) ShellOps.BinChanged();
                });
            turn.Dispose();
            _ = LoadBins(BinSources);
            if (back > 0)
            {
                _main.RefreshAfterFileChanges(restored);
                _main.Toast(back == 1 ? Words.Get("Restored 1 item") : string.Format(Words.Get("Restored {0} items"), back.ToString("N0")), kind: NoteKind.Done);
            }
            if (notBack.Count == 0) return;
            ErrorLog.Add("recover", Words.Get("Some items could not be restored"), failed);
            Dialogs.Info(owner, Words.Get("Some items could not be restored"), string.Join("\n", notBack.Take(12)) + (notBack.Count > 12 ? "\n" + string.Format(Words.Get("… and {0} more."), (notBack.Count - 12).ToString("N0")) : ""));
        }
    }
}
