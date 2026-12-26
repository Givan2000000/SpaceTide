using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using static Spacetide.Core.FileErasure;

namespace Spacetide.UI.Views
{
    internal partial class DeleteFilesView
    {
#if TESTS
        /// <summary>Given the progress card of a run of several items, as it begins.</summary>
        internal static Action<BusyCard> BeforeRunForTests;
        internal static Action<string> HeldForTests;
#endif

        const string NoAnswer = "Windows did not say why.";

        static string Question(Method method) => method switch
        {
            Method.Recycle => "Move {0} to Recycle Bin?",
            Method.Delete => "Delete {0} permanently?",
            _ => "Overwrite and delete {0}?"
        };

        static string Answer(Method method) => method switch
        {
            Method.Recycle => "Move {0} to Recycle Bin",
            Method.Delete => "Delete {0} permanently",
            _ => "Overwrite and delete {0}"
        };

        /// <summary>Asks once more, with everything it means for these items.</summary>
        /// <param name="gone">How many of the chosen items are no longer there: they are not asked about.</param>
        /// <param name="changed">How many files are not as they were listed.</param>
        /// <param name="passes">How often each file is written over; 0 for not at all.</param>
        bool Asked(Target[] batch, int gone, int changed, Method method, int passes, bool verify)
        {
            int folders = batch.Count(item => item.IsFolder);
            long bytes = batch.Sum(item => item.Bytes);
            string Titled(string text) => string.Format(Words.Get(text), ToolList.Items(batch.Length, folders));
            long subfolders = batch.Sum(item => (long)item.SubfolderCount);
            string what = ToolList.Items(batch.Length, folders);
            if (subfolders > 0) what += ", " + CountLabel(subfolders, "subfolder", "subfolders");
            if (folders > 0) what += ", " + CountLabel(batch.Sum(item => (long)item.FileCount), "file", "files");
            string means = passes > 0 ? string.Format(Words.Get(passes == 1
                    ? verify ? "{0}. 1 full write per file, then read back and verify before permanent deletion. Stopping can leave a partly overwritten file."
                        : "{0}. 1 full write per file before permanent deletion. Stopping can leave a partly overwritten file."
                    : verify ? "{0}. {1} full writes per file, then read back and verify before permanent deletion. Stopping can leave a partly overwritten file."
                        : "{0}. {1} full writes per file before permanent deletion. Stopping can leave a partly overwritten file."), MethodPicker.Choices[(int)method].Content, passes) :
                method == Method.Delete ? Words.Get("Skip the Recycle Bin. This cannot be undone.") : Words.Get("You can restore these items until the bin is emptied.");
            var drive = Freeing(batch).Drive;
            var notes = new List<string>();
            if (gone > 0) notes.Add(ToolList.Gone(gone));
            if (changed > 0) notes.Add(string.Format(Words.Get("Changed since the list was made: {0}. The sizes here are those of now."), ToolList.Items(changed, 0)));
            if (passes > 0 && drive?.Trim == true)
                notes.Add(string.Format(Words.Get("{0} is an SSD. It can keep older copies of a file even after overwriting, and so can restore points and backups."), DriveRoom.Short(drive)));
            var items = new ReviewTable.Items(batch.Length, i => new ReviewTable.Row(batch[i]), null, detailIsSize: true)
            {
                Largest = batch.Max(item => item.Bytes),
                Summary = what + ", " + Format.Bytes(bytes),
                Warning = notes.Count > 0 ? string.Join("\n", notes) : null,
                Aside = passes == 0 ? RoomText(MostOn(batch)) : string.Format(Words.Get(verify ? "{0} to write, {1} to read back" : "{0} to write"), Format.Bytes(bytes * passes), Format.Bytes(bytes)),
            };
            return Dialogs.Confirm(_main, Titled(Question(method)), means, Titled(Answer(method)), danger: true, review: true, items: items);   // (Enter on the page opens this question, so it does not answer it too)
        }

        void Review_Click(object sender, RoutedEventArgs e) => Run(Choice);

        async void Run(Method method)
        {
            if (_stop != null || _adding || !Review.IsEnabled || !TryPasses(out int passes)) return;
            var batch = ToolList.WithoutCovered(Picked.Batch<Target>().ToArray(), StringComparer.Ordinal);
            if (batch.Length == 0) return;
            bool overwrite = method >= Method.Zero;
            bool verify = overwrite && (method == Method.ThreePass || Verify.IsChecked == true);
            string action = method == Method.Recycle ? Words.Get("Move to Recycle Bin") : overwrite ? Words.Get("Overwrite and delete") : Words.Get("Delete permanently");
            using var stop = _stop = new CancellationTokenSource();
            Picked.Locked = true;
            MethodPicker.IsEnabled = OverwriteOptions.IsEnabled = false;
            Went went = null;
            var gone = Array.Empty<Target>();
            var fresh = new HashSet<string>(StringComparer.Ordinal);   // (read again just now: folders whole, files that changed)
            try
            {
                using var running = new Controls.RunningButton(Review, stop, Words.Get("Stop"));
                // the question comes with the click, whatever else is at work, and is about what is on the drive now
                (batch, gone) = await LookOver(batch, fresh, stop);
                if (batch.Length == 0) return;
                async Task<bool> Ask() => await _main.AnswerOn("delete") && running.Asked(() => Asked(batch, gone.Length, batch.Count(item => !item.IsFolder && fresh.Contains(item.Path)), method, overwrite ? passes : 0, verify));
                if (!await Ask()) return;
                using var turn = _main.ScheduleWork("delete", action + ": " + (batch.Length == 1 ? batch[0].Name : ToolList.Items(batch.Length, batch.Count(item => item.IsFolder))), stop.Token,
                    resource: MainWindow.WorkResource.FileChanges, places: () => Places(batch, method != Method.Recycle), shows: true);
                if (!await turn.Ready) return;
                // (what went ahead of it may have put something into the folders: only then it is asked again)
                if (turn.Waited && await HoldMoreNow(batch, stop) && !await Ask()) return;
                went = await Work(batch, method, passes, verify, action, stop);
                went.Gone = gone.Concat(went.Gone).ToArray();
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                if (!_main.IsClosed) _main.Toast(Words.Get("Deletion stopped."));
            }
            catch (Exception ex) { if (!_main.IsClosed) Dialogs.Info(_main, Words.Get("Deletion interrupted"), CopyStatus.Reason(ex.Message)); }
            finally
            {
                Target[] taken = null;
                if (went == null)
                {
                    // nothing was done: what was found out about the items stays in the list
                    foreach (var item in gone) _queue[item.Path] = (Target)item.AsGone();
                    foreach (var item in batch)
                        if (fresh.Contains(item.Path)) _queue[item.Path] = item.Folder == null ? item : new Target(item.Path, item.Stamp, item.Folder, item.Folder.Root);
                }
                else
                {
                    var folders = ToolList.Folders(went.Done.Concat(went.Permanent), StringComparer.Ordinal);
                    taken = ToolList.TakeOff(_queue, _queue.Values.Where(item => went.Paths.Contains(item.Path) || ToolList.Inside(item.Path, folders)));
                    foreach (var item in went.Gone) _queue.Remove(item.Path);
                    foreach (var part in went.Parts)
                        if (part.Still != null) _queue[part.Was.Path] = part.Still;
                    foreach (var item in went.Damaged) _queue[item.Path] = item;
                }
                _stop = null;
                Picked.Locked = false;
                MethodPicker.IsEnabled = OverwriteOptions.IsEnabled = true;
                if (went?.Paths.Count > 0) _drives.Forget();
                if (went != null) Refilter();
                else
                {
                    Picked.Relist();   // (what was chosen stays so: the button would take the whole list the next time)
                    if (gone.Length > 0) Picked.ShowGone(more: true);
                }
                if (went != null)
                {
                    var left = new HashSet<string>(went.Left.Where(item => !went.TakenOut.Contains(item.Path)).Concat(went.Parts.Select(part => part.Was)).Select(item => item.Path), StringComparer.Ordinal);
                    var outcome = Result(went);
                    _noBin = method == Method.Recycle && left.Count > 0 && went.Left.Where(item => left.Contains(item.Path)).All(item => ShellRecycle.OnlyForGood(went.Reason(item)));
                    _undo = method == Method.Recycle && went.Log.File != null ? (went.Log.File, went.Log.Began, outcome.Title) : default;
                    _forGood = method != Method.Recycle && (went.Paths.Count > 0 || went.Files > 0);
                    Show(outcome, left, went.Parts.Length > 0);
                    _taken = _undo.File == null ? null : taken;
                }
                if (went != null)
                {
                    // As Explore's own delete does: what went leaves the scans at once, its size taken off the folders it was
                    // in. Reconcile any partial deletions, overwritten files and the destination in the Recycle Bin.
                    await AppState.I.TakeOff(went.Paths.Concat(went.Gone.Select(item => item.Path)).ToList());
                    var changed = went.Parts.Select(part => part.Was.Path).Concat(went.Damaged.Select(file => file.Path)).ToList();
                    if (method == Method.Recycle && went.Done.Length > 0)
                        changed.AddRange(MainWindow.ChangedBins(went.Done.Select(item => item.Path)));
                    var folders = ToolList.Folders(went.Done.Concat(went.Permanent), StringComparer.Ordinal);
                    if (folders.Count > 0 && AppState.I.Tree is FileTree tree) changed.AddRange(ScanSet.Parts(tree.Target).Where(path => ToolList.Inside(path, folders)));
                    if (changed.Count > 0) _main.RefreshAfterFileChanges(changed, went.Parts.Select(part => part.Was.Path));
                }
            }
        }

        /// <summary>What became of the items of a run.</summary>
        sealed class Went
        {
            internal Method Method;
            internal Target[] Done, Permanent = Array.Empty<Target>(), Left, Gone = Array.Empty<Target>();
            /// <summary>Folders with something in them that could not go: how much of them went, and what is still there (null where that could not be told).</summary>
            internal (Target Was, long Files, long Bytes, Target Still)[] Parts = Array.Empty<(Target, long, long, Target)>();
            /// <summary>What in those folders could not go: the first of them, and how many that are.</summary>
            internal List<(string Path, string Why)> Stayed = new List<(string, string)>();
            internal long StayedCount;
            /// <summary>Files this run wrote to and that are still there, as they are now.</summary>
            internal List<Target> Damaged = new List<Target>();
            internal HashSet<string> TakenOut = new HashSet<string>(StringComparer.Ordinal);
            /// <summary>Everything that was listed and is gone.</summary>
            internal HashSet<string> Paths = new HashSet<string>(StringComparer.Ordinal);
            internal long Files, Bytes;
            internal Func<IPickedItem, string> Reason;
            internal bool Stopped;
            internal TimeSpan Took;
            internal (string File, DateTime Began) Log;
        }

        /// <summary>What a small file costs beside its bytes, as bytes: opening it, sending each pass to the drive and removing it.</summary>
        const long FileWeight = 1 << 20;

        async Task<Went> Work(Target[] batch, Method method, int passes, bool verify, string action, CancellationTokenSource stop)
        {
            bool overwrite = method >= Method.Zero;
            var pause = new WorkPause();
            using var busy = _main.ShowBusy("delete", action, stop.Cancel, Words.Get("Stop"), holdsResults: false, pause: pause);
            var watch = Stopwatch.StartNew();
            var began = DateTime.Now;
            using var history = Actions.History("Delete");
            history.Pause = pause;
            if (overwrite) history.Method = method + " " + passes + (verify ? " verified" : "");
            IntPtr window = new WindowInteropHelper(_main).Handle;
            var why = new string[batch.Length];
            var parts = new (Target Was, long Files, long Bytes, Target Still)[batch.Length];
            var went = new Went { Method = method };
            string interrupted = null;
            var progress = new FastDelete.Progress
            {
                Removed = (path, bytes) =>
                {
                    history.Record(FileHistory.Deleted, path, bytes);
                    if (_queue.ContainsKey(path))
                        lock (went.Paths) went.Paths.Add(path);
                },
                Damaged = (path, bytes) => history.Record(FileHistory.Damaged, path, bytes)
            };
            void Done(Target file, bool recycled)
            {
                lock (went.Paths) went.Paths.Add(file.Path);
                RemovedHere.Note(file.Path, recycled);
            }
            // with more than one item, each not yet begun can be held back or removed while the others go on.  Its state
            // changes only by compare-and-swap, so an item is never both begun and removed: the card moves it between
            // Waiting, Held and Removed, the run from Waiting to Begun and then to one of the others.
            // (Permanent: gone, though it was to go to the Recycle Bin; NotThere: somebody else took it away)
            const int Waiting = 0, Held = 1, Removed = 2, Begun = 3, Finished = 4, NotDone = 5, Permanent = 6, InPart = 7, NotThere = 8;
            var states = new int[batch.Length];
            // (what is taken off on the way is no longer part of what there is to do)
            long files = batch.Sum(item => (long)item.FileCount), folders = batch.Sum(item => item.IsFolder ? item.SubfolderCount + 1L : 0), bytes = batch.Sum(item => item.Bytes);
            int each = overwrite ? passes + (verify ? 1 : 0) : 1;
            var indexOf = new Dictionary<string, int>(batch.Length, StringComparer.Ordinal);
            for (int k = 0; k < batch.Length; k++) indexOf[batch[k].Path] = k;
            // Keep the observed state. Resume can turn Held back into Waiting immediately.
            int Begin(int k)
            {
                int state = Interlocked.CompareExchange(ref states[k], Begun, Waiting);
#if TESTS
                if (state == Held) HeldForTests?.Invoke(batch[k].Name);
#endif
                return state;
            }
            void Failed(int index, string reason)
            {
                why[index] = reason;
                Volatile.Write(ref states[index], NotDone);
            }
            BusyItem[] rows = null;
            int at = -1;             // the item that shows how far it is, and where the count stood when it began
            long since = 0;
            long So() => overwrite ? Interlocked.Read(ref progress.Written) : Interlocked.Read(ref progress.Files) + Volatile.Read(ref progress.Errors);
            var shown = new int[batch.Length];
            void ShowRows()
            {
                bool any = false;
                foreach (var row in rows)
                {
                    int state = Volatile.Read(ref states[row.Index]);
                    if (shown[row.Index] == state + 1 && state != Begun) continue;   // (of a long list only a few change at a time)
                    shown[row.Index] = state + 1;
                    any = true;
                    switch (state)
                    {
                        case Finished:
                        case Permanent: row.Show(Words.Get("Done"), "Done", -1, true); break;
                        case NotDone: row.Show(Words.Get("Not deleted"), "Failed", -1, true); break;
                        case InPart: row.Show(Words.Get("In part"), "Failed", -1, true); break;
                        case NotThere: row.Show(Words.Get("Gone"), "Off", -1, true); break;
                        case Removed: row.Show(Words.Get("Removed"), "Off", -1, true); break;
                        case Begun:
                            var item = batch[row.Index];
                            long whole = overwrite ? item.Bytes * each : item.FileCount;
                            row.Show(Words.Get(method == Method.Recycle ? "Recycling" : "Deleting"), "",
                                row.Index == Volatile.Read(ref at) && whole > 1 ? Math.Min(1, (So() - Interlocked.Read(ref since)) / (double)whole) : -1, false, committed: true);
                            break;
                        case Held: row.Show(Words.Get("Paused"), "Held", -1, false); break;
                        default: row.Show(Words.Get("Waiting"), "", -1, false); break;
                    }
                }
                if (any) busy.ItemsShown();
            }
            if (batch.Length > 1)
            {
                rows = batch.Select((item, k) => new BusyItem(k, item.Name, item.Path, item.IsFolder)).ToArray();
                busy.ShowItems(rows, (row, hold) =>
                {
                    Interlocked.CompareExchange(ref states[row.Index], hold ? Held : Waiting, hold ? Waiting : Held);
                    ShowRows();
                }, row =>
                {
                    for (int s; (s = Volatile.Read(ref states[row.Index])) <= Held;)
                        if (Interlocked.CompareExchange(ref states[row.Index], Removed, s) == s)
                        {
                            var item = batch[row.Index];
                            (files, folders, bytes) = (files - item.FileCount, folders - (item.IsFolder ? item.SubfolderCount + 1 : 0), bytes - item.Bytes);
                            break;
                        }
                    ShowRows();
                });
                ShowRows();
            }
            // Read on the window's own clock: the run only counts, and is never held up by what is shown of it.
            var recent = new CopyStatus.Recent();
            int ticks = 0;
            void ShowProgress()
            {
                long done = Interlocked.Read(ref progress.Files), met = done + Volatile.Read(ref progress.Errors), so = overwrite ? So() : Interlocked.Read(ref progress.Bytes);
                double fraction = overwrite ? (so + (double)met * FileWeight) / Math.Max(1, bytes * (double)each + files * (double)FileWeight)
                    : (met + Interlocked.Read(ref progress.Dirs)) / Math.Max(1.0, files + folders);
                // (how far Windows is inside the one item it recycles, it does not say)
                if (method == Method.Recycle && batch.Length == 1) fraction = -1;
                string now = Volatile.Read(ref progress.Now);
                int pass = progress.Pass;
                if (now != null)
                    now = !overwrite ? FileTree.FolderOf(now) : FileTree.NameIn(now) +
                        (pass > passes ? "  " + Words.Get("(verifying)") : pass > 0 && passes > 1 ? "  " + string.Format(Words.Get("(pass {0} of {1})"), pass, passes) : "");
                var (perSecond, filesPerSecond) = recent.Rate(0, Math.Max(0.05, (watch.Elapsed - pause.Held).TotalSeconds), so, done);
                if (!overwrite) perSecond = 0;
                busy.Update(null, Math.Min(1, fraction), CopyStatus.Tally(done, files, so, bytes * each) + (now == null ? "" : "\n" + now),
                    method == Method.Recycle ? "" : CopyStatus.Speed(perSecond, filesPerSecond, done), perSecond);
                if (rows != null && ticks++ % 2 == 0) ShowRows();
            }
            ShowProgress();
#if TESTS
            if (rows != null) BeforeRunForTests?.Invoke(busy);
#endif
            // what was held back, once the rest is done: each as it goes on, or is removed
            void Later(List<int> held, Action<List<int>> run)
            {
                while (!stop.IsCancellationRequested)
                {
                    List<int> going = null;
                    lock (held)
                    {
                        // Partition once. A second state read could lose an item resumed during this pass.
                        held.RemoveAll(k =>
                        {
                            int state = Volatile.Read(ref states[k]);
                            if (state == Waiting) (going ??= new List<int>()).Add(k);
                            return state != Held;
                        });
                        if (held.Count == 0 && going == null) return;
                    }
                    if (going == null) stop.Token.WaitHandle.WaitOne(50);
                    else run(going);
                }
            }
            void RecycleAll()
            {
                var held = new List<int>();
                void Recycle(string[] paths)
                {
                    int deferred = -1;
                    string error = ShellRecycle.Run(paths, window,
                        (path, recycled) =>
                        {
                            int k = indexOf[path];
                            Done(batch[k], recycled);
                            history.Record(recycled ? FileHistory.Recycled : FileHistory.Deleted, path, batch[k].Bytes);
                            Interlocked.Add(ref progress.Files, batch[k].FileCount);
                            Interlocked.Add(ref progress.Bytes, batch[k].Bytes);
                            if (batch[k].IsFolder) Interlocked.Add(ref progress.Dirs, batch[k].SubfolderCount + 1);
                            Volatile.Write(ref states[k], recycled ? Finished : Permanent);
                        },
                        path =>
                        {
                            pause.Wait(stop.Token);   // asked of each file before Windows recycles it
                            if (stop.IsCancellationRequested) return false;
                            // held back or removed: refused here, which Windows takes as this item's failure - the
                            // rest goes on, and failed below tells it from a real one
                            int k = indexOf[path], state = Begin(k);
                            if (state == Held) deferred = k;
                            if (state != Waiting && state != Begun)
                                throw new OperationCanceledException();
                            var item = batch[k];
                            progress.Now = path;
                            try
                            {
                                if (item.Folder != null) CheckFolder(item, stop.Token);
                                else if (!item.Same(FileErasure.Review(path)))
                                    throw new IOException("The file changed since review. Remove it from the list and add it again.");
                            }
                            catch (Exception ex) when (QueueList.IsGone(ex)) { Volatile.Write(ref states[k], NotThere); throw; }
                            return true;
                        }, failed: (path, reason) =>
                        {
                            int k = indexOf[path], state = Volatile.Read(ref states[k]);
                            if (k == deferred) { deferred = -1; lock (held) held.Add(k); }
                            else if (state is not (Removed or NotThere)) Failed(k, reason);
                        }, stop: stop.Token);
                    interrupted ??= error;
                }
                Recycle(batch.Select(f => f.Path).ToArray());
                Later(held, going => Recycle(going.Select(k => batch[k].Path).ToArray()));
            }
            void EraseAll()
            {
                using var writer = new FileErasure.Writer(method, passes, verify) { Progress = progress };
                int workers = overwrite ? 1 : FastDelete.DefaultThreads(batch[0].Path);
                // one item in its turn; false once stopped
                bool Erase(int i)
                {
                    var file = batch[i];
                    try
                    {
                        if (file.Folder == null)
                        {
                            writer.Remove(file, stop.Token);
                            Interlocked.Increment(ref progress.Files);
                            Interlocked.Add(ref progress.Bytes, file.Bytes);
                            Done(file, false);
                            history.Record(FileHistory.Deleted, file.Path, file.Bytes);
                            Volatile.Write(ref states[i], Finished);
                            return true;
                        }
                        long filesBefore = progress.Files, bytesBefore = progress.Bytes, dirsBefore = progress.Dirs;
                        var result = RemoveFolder(file, overwrite ? writer : null, progress, stop.Token, out var rest);
                        if (result.RootRemoved)
                        {
                            Done(file, false);
                            Volatile.Write(ref states[i], Finished);
                        }
                        else if (result.Stayed.Count == 1 && result.Stayed[0].Path == file.Path && progress.Files == filesBefore && progress.Dirs == dirsBefore)
                            Failed(i, result.Stayed[0].Why);
                        else if (result.Stayed.Count > 0 || progress.Files > filesBefore || progress.Dirs > dirsBefore)
                        {
                            bool any = progress.Files > filesBefore || progress.Dirs > dirsBefore;
                            parts[i] = (file, progress.Files - filesBefore, progress.Bytes - bytesBefore, any ? rest : file);
                            went.Stayed.AddRange(result.Stayed.Take(1000 - Math.Min(1000, went.Stayed.Count)));
                            went.StayedCount += result.Errors;
                            Volatile.Write(ref states[i], InPart);
                        }
                    }
                    catch (OperationCanceledException) { return false; }
                    catch (Exception ex) when (QueueList.IsGone(ex)) { Volatile.Write(ref states[i], NotThere); }
                    catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException || ex is CryptographicException)
                    {
                        Interlocked.Increment(ref progress.Errors);
                        Failed(i, ShellRecycle.Failure(ex));
                        if (file.Folder == null && writer.Damaged && AfterDamage(file.Path, file.Id, file.Bytes) is Target now) went.Damaged.Add(now);
                    }
                    return true;
                }
                var later = new List<int>();
                bool TryErase(int i)
                {
                    int state = Begin(i);
                    if (state == Waiting)
                    {
                        if (workers == 1 || batch[i].IsFolder)
                        {
                            Interlocked.Exchange(ref since, So());
                            Volatile.Write(ref at, i);
                        }
                        return Erase(i);
                    }
                    if (state == Held) lock (later) later.Add(i);
                    return true;
                }
                // files side by side, as those inside a folder go; the folders one after another, each on all threads itself
                void All(IReadOnlyList<int> these)
                {
                    if (workers > 1)
                    {
                        var single = these.Where(i => !batch[i].IsFolder).ToArray();
                        Parallel.For(0, single.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, (n, loop) =>
                        {
                            if (stop.IsCancellationRequested || !TryErase(single[n])) loop.Stop();
                        });
                        these = these.Where(i => batch[i].IsFolder).ToArray();
                    }
                    foreach (int i in these)
                        if (stop.IsCancellationRequested || !TryErase(i)) return;
                }
                All(Enumerable.Range(0, batch.Length).ToArray());
                Later(later, All);
            }
            using (CopyView.Every(150, ShowProgress))
                try { await Task.Run(() => WorkPause.Run(pause, method == Method.Recycle ? RecycleAll : EraseAll)); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { interrupted = ex.GetBaseException().Message; }   // (what went until then is told as ever)

            Target[] Those(params int[] kinds) => Enumerable.Range(0, batch.Length).Where(k => kinds.Contains(states[k])).Select(k => batch[k]).ToArray();
            (went.Done, went.Permanent, went.Left, went.Gone) = (Those(Finished), Those(Permanent), Those(Waiting, Held, Begun, NotDone, Removed), Those(NotThere));
            went.Parts = parts.Where(part => part.Was != null).ToArray();
            went.TakenOut.UnionWith(Those(Removed).Select(item => item.Path));
            went.Stopped = stop.IsCancellationRequested;
            went.Reason = item => why[indexOf[item.Path]] ?? (went.TakenOut.Contains(item.Path) ? "You took it out of this run." :
                went.Stopped ? "The run was stopped before this item was done." : interrupted ?? NoAnswer);
            (went.Files, went.Bytes) = (progress.Files, progress.Bytes);
            went.Took = watch.Elapsed - pause.Held;
            history.Stopped = went.Stopped;
            history.Left = went.Left.Sum(item => went.TakenOut.Contains(item.Path) ? 0L : Math.Max(1, item.FileCount)) + went.Parts.Sum(part => Math.Max(1L, part.Was.FileCount - part.Files));
            went.Log = (history.LogFile, began);
            return went;
        }

        // ------------------------------------------------------------------ before the question

        /// <summary>So long, in milliseconds, the click waits for what the drive says of the chosen files.  What a slow one has not
        /// said by then the run finds out: it looks at every file right before that goes, and leaves one that changed.</summary>
        const int LookFor = 1500;

        /// <summary>The chosen items as the drive has them now: those that are gone apart, files that changed with their size of
        /// now, and each folder listed from a scan read whole.</summary>
        /// <param name="fresh">Told of the folders and files that were read.</param>
        async Task<(Target[] There, Target[] Gone)> LookOver(Target[] batch, HashSet<string> fresh, CancellationTokenSource stop)
        {
            var there = (Target[])batch.Clone();
            var gone = await Reading(stop, (progress, at) =>
            {
                var changed = new List<int>();
                var away = ToolList.NoLongerThere(batch, (i, now) =>
                {
                    if (batch[i].IsFolder || now.Length == batch[i].Bytes && now.LastWriteTimeUtc.ToFileTimeUtc() == batch[i].Modified) return;
                    lock (changed) changed.Add(i);
                }, LookFor);
                Parallel.ForEach(changed, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = stop.Token }, i =>
                {
                    try { there[i] = FileErasure.Review(batch[i].Path); }
                    catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException) { return; }   // (the run says why it cannot go)
                    lock (fresh) fresh.Add(batch[i].Path);
                });
                return away;
            });
            if (gone.Length > 0)
            {
                var away = new HashSet<Target>(gone);
                there = Array.FindAll(there, item => !away.Contains(item));
            }
            if (!Array.Exists(there, item => item.NeedsFolderReview)) return (there, gone);
            foreach (var item in there)
                if (item.NeedsFolderReview) fresh.Add(item.Path);
            await Reading(stop, (progress, at) =>
            {
                for (int i = 0; i < there.Length; i++)
                {
                    var item = there[i];
                    if (!item.NeedsFolderReview) continue;
                    WorkPause.Point(stop.Token);
                    at(item.Path);
                    try { there[i] = ReviewFolder(item.Path, item.Stamp, progress, stop.Token); }
                    catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException || ex is ScanException)
                    { throw new IOException(item.Path + "\n\n" + ex.Message, ex); }
                }
                return true;
            });
            return (there, gone);
        }

        /// <summary>Looks at the folders of the batch again, once its turn has come: true when one holds more than was asked about.</summary>
        Task<bool> HoldMoreNow(Target[] batch, CancellationTokenSource stop) => Reading(stop, (progress, at) =>
        {
            bool more = false;
            for (int i = 0; i < batch.Length; i++)
            {
                var item = batch[i];
                if (item.Folder == null) continue;
                WorkPause.Point(stop.Token);
                at(item.Path);
                try { CheckFolder(item, stop.Token); }
                catch (Exception changed) when (changed is IOException || changed is Win32Exception || changed is UnauthorizedAccessException)
                {
                    try
                    {
                        batch[i] = ReviewFolder(item.Path, item.Stamp, progress, stop.Token);
                        more |= HoldsMore(batch[i].Folder, batch[i].Folder.Root, item.Folder, item.Folder.Root);
                    }
                    catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException || ex is ScanException) { }   // (the run says why it cannot go)
                }
            }
            return more;
        });

        static WorkPlaces Places(Target[] batch, bool frees)
        {
            var places = new WorkPlaces(frees);
            foreach (var item in batch) places.Writes(item.Path);
            return places;
        }

        /// <summary>Reads on the drive while the window stays free, with a card once that takes a moment.</summary>
        /// <param name="read">Given what counts what it reads, and whom to tell where it is.</param>
        async Task<T> Reading<T>(CancellationTokenSource stop, Func<ScanProgress, Action<string>, T> read)
        {
            var pause = new WorkPause();
            var progress = new ScanProgress { Pause = pause };
            string path = null, lastDetail = null;
            BusyCard busy = null;
            void Show()
            {
                if (stop.IsCancellationRequested || _main.IsClosed) return;
                string now = Volatile.Read(ref path);
                busy ??= _main.ShowBusy("delete", Words.Get(now == null ? "Checking selected items…" : "Reviewing current folder contents"), stop.Cancel, Words.Get("Stop"), holdsResults: false, pause: pause, prepares: true);
                string detail = now == null ? "" : $"{CountLabel(Interlocked.Read(ref progress.Files), "file", "files")}, " +
                    $"{CountLabel(Interlocked.Read(ref progress.Dirs), "folder", "folders")}\n{now}";
                if (detail != lastDetail) busy.Update(null, -1, lastDetail = detail);
            }
            using (CopyView.Every(200, Show))
                try { return await Task.Run(() => WorkPause.Run(pause, () => read(progress, at => Volatile.Write(ref path, at))), stop.Token); }
                finally { busy?.Dispose(); }
        }
    }
}
