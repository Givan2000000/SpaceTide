using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    internal partial class CopyView
    {
        internal int JobNumber;
        internal bool Transferring => _stop != null;
        /// <summary>Started, and still in the queue.</summary>
        internal bool Queued { get; private set; }
        internal bool ListBusy => Transferring || _adding;
        internal bool EmptyList => !ListBusy && Picked.Total == 0;
        internal string JobName => (Moving ? Words.Get("Move") : Words.Get("Copy")) + " #" + JobNumber;
        string JobItems => _batch?.Length == 1 ? _batch[0].Name : Picked.BatchLabel;
        string JobTarget => Here ? "" : _jobTarget ?? To.Text;
        /// <summary>What goes where; empty while nothing is listed.</summary>
        internal string JobWhat => Picked.Total == 0 && _batch == null ? "" : JobTarget.Length == 0 ? JobItems : string.Format(Words.Get("{0} to {1}"), JobItems, JobTarget);
        internal string JobLabel => JobName + "    " + JobItems + (JobTarget.Length == 0 ? "" : "   →   " + TargetName);
        /// <summary>The same in a sentence.</summary>
        internal string JobShort => JobName + ", " + (JobTarget.Length == 0 ? JobItems : string.Format(Words.Get("{0} to {1}"), JobItems, TargetName));
        string TargetName
        {
            get
            {
                string target = JobTarget, folder = target.TrimEnd('\\');
                int i = folder.LastIndexOf('\\');
                return i < 0 ? target : folder.Substring(i + 1);
            }
        }

        internal bool DirectTransfer => _batch != null;

        Item[] _batch;
        string _jobTarget;
        /// <summary>What the run whose result is on show did, for Retry, which takes only the rest; null for nothing to take.</summary>
        CopyPlan.Earlier _rest;
        HashSet<string> _reads, _writes;

        // Only index paths when two transfers actually meet.
        void IndexPaths()
        {
            if (_writes == null) (_reads, _writes) = Paths(_batch, _jobTarget, Moving, Clash == CopyClash.KeepBoth);
        }

        /// <summary>What a run reads and writes. Reserve a directory with all its descendants. Sorting and preview moves compute destinations later.</summary>
        static (HashSet<string> Reads, HashSet<string> Writes) Paths(Item[] batch, string target, bool move, bool numbered)
        {
            var reads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var writes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (numbered) writes.Add(target.TrimEnd('\\'));
            foreach (var item in batch)
            {
                (move ? writes : reads).Add(item.Path.TrimEnd('\\'));
                if (!numbered)
                {
                    string leaf = item.Path.Length <= 3 ? item.Path.Substring(0, 1) : item.Name;
                    if (!writes.Add(Path.Combine(target, leaf).TrimEnd('\\')))
                    {
                        // Repeated leaf names can generate numbered siblings.
                        writes.Add(target.TrimEnd('\\'));
                        numbered = true;
                    }
                }
            }
            return (reads, writes);
        }

        /// <summary>The same for the order of the tasks; a folder that is a link is gone through.</summary>
        static WorkPlaces Places(Item[] batch, string target, bool move, bool numbered)
        {
            var places = new WorkPlaces();
            var (reads, writes) = Paths(batch, target, move, numbered);
            foreach (string path in reads) places.Reads(path);
            foreach (string path in writes) places.Writes(path);
            foreach (var item in batch)
                if (item.IsFolder)
                {
                    if (!move) places.Reads(item.Path, through: true);
                    if (item.Path.Length > 3) places.Writes(Path.Combine(target, item.Name), through: true);
                }
            places.Fills(target);
            return places;
        }

        internal bool CanShareWith(CopyView other)
        {
            if (_batch == null || other?._batch == null) return false;
            IndexPaths();
            other.IndexPaths();
            return WorkPlaces.Common(_writes, other._writes) == null && WorkPlaces.Common(_writes, other._reads) == null && WorkPlaces.Common(_reads, other._writes) == null;
        }

        void Go_Click(object sender, RoutedEventArgs e) => Start(null);

        /// <param name="earlier">What a run did before this one, which takes the rest; null for all of what is chosen.</param>
        async void Start(CopyPlan.Earlier earlier)
        {
            if (_stop != null || _adding || !Go.IsEnabled) return;
            bool review = ReviewMove;
            if (Picked.Scanned is ScanFiles files && !files.Current)
            {
                _main.Toast(Words.Get("The scan changed. Open the matching files again."));
                return;
            }
            var chosen = review ? null : Picked.Batch<Item>().ToArray();
            var batch = review ? null : ToolList.WithoutCovered(chosen, StringComparer.OrdinalIgnoreCase);
            if (!review && batch.Length == 0) return;
            bool move = Moving;
            var clash = Clash;
            string doing = move ? Words.Get("Moving") : Words.Get("Copying");
            string target;
            try
            {
                target = Here ? "" : Environment.ExpandEnvironmentVariables(To.Text.Trim().Trim('"'));
                if (!Here)
                {
                    string full = IgnoredPaths.Normalize(target) ?? throw new ArgumentException();
                    if (!review) target = full;
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is IOException)
            {
                Dialogs.Info(_main, Words.Get("Choose where the items go"), Words.Get("Enter a whole path, such as E:\\Backup, or choose a folder with Browse."));
                return;
            }
            bool verify = move ? Settings.Current.VerifyMoves : Verify.IsChecked == true;
            // (a copy finishes early unless Settings says to wait for the drive, and then Fast copy can still ask it to)
            bool wait = Settings.Current.CopyWaitForDrive;
            bool fast = FastCopy.IsChecked == true;
            bool recordUndo = move && Settings.Current.KeepMoveUndo;
            bool skipFlush = move && !verify && Settings.Current.SkipMoveFlush;
            bool prepared = _readAhead.Stop();
            // (the picture on show is that of the run before: what it did is not in this one)
            Route.AtLeast |= earlier != null;
            if (earlier != null)
                foreach (var box in Route.Left) box.Dim |= box.Path != null && !Array.Exists(batch, item => PathScope.IsUnder(item.Path, box.Path));
            using var stop = _stop = new CancellationTokenSource();
            Picked.Locked = true;
            LockStrip(true);
            CopyResult result = null;
            CopyItems items = null;
            Outcome outcome = null;
            var finished = new List<Item>();
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            (_undo, _taken, _left) = (null, null, null);
            CopyPlan.Earlier rest = null;
            var watch = Stopwatch.StartNew();
            var pause = new WorkPause();
            Flow.Over = Route;
            OfferFolders(null);
            Flow.Runs = () => !pause.Paused;
            try
            {
                using var running = new Controls.RunningButton(Go, stop, Words.Get("Stop"));
                _batch = batch;
                _jobTarget = target;
                if (!_main.BeginTransfer(this)) return;
                bool numbered = clash == CopyClash.KeepBoth;
                using var turn = _main.ScheduleWork("copy", JobLabel, stop.Token, resource: MainWindow.WorkResource.FileChanges, transfer: this,
                    places: review ? null : () => Places(batch, target, move, numbered), shows: true);
                Queued = turn.Waiting;
                bool ready = await turn.Ready;
                Queued = false;
                if (!ready) return;

                if (review)
                {
                    outcome = await MoveWithPreview(target, pause, stop, running);
                    return;
                }

                // what there is to copy, and what is in its way
                long listedFiles = 0, listedBytes = 0;
                string[] picked = batch.Select(item => item.Path).ToArray();
                CopyPlan plan;
                string room = null;
                using (var listing = _main.ShowBusy("copy", move ? Words.Get("Reading what to move") : Words.Get("Reading what to copy"), stop.Cancel, Words.Get("Stop"), holdsResults: false, transfer: this))
                using (Every(150, () => listing.Update(null, -1,
                    $"{ToolList.Count(Interlocked.Read(ref listedFiles), "file", "files")}, {Format.Bytes(Interlocked.Read(ref listedBytes))}")))
                    plan = await Task.Run(() => StuckCalls.Guard(stop.Token, _ =>
                    {
                        var made = CopyPlan.Make(picked, target, clash, Environment.ProcessorCount, stop.Token,
                            (files, bytes) => { Interlocked.Exchange(ref listedFiles, files); Interlocked.Exchange(ref listedBytes, bytes); }, move, earlier: earlier);
                        room = CopyRun.NoRoom(made);
                        return made;
                    }));
                stop.Token.ThrowIfCancellationRequested();
                if (room != null)
                {
                    turn.Dispose();
                    Dialogs.Info(_main, Words.Get("Not enough room"), CopyStatus.Reason(room));
                    return;
                }
                if (plan.Replaced > 0 && (!await _main.AnswerOn("copy", this, stop.Token) || !running.Asked(() => Dialogs.Confirm(_main, string.Format(Words.Get("Replace {0}?"), ToolList.Count(plan.Replaced, "file", "files")),
                        string.Format(Words.Get(plan.Replaced == 1
                            ? move ? "{0} ({1}) in {2} is replaced by the file you move there. A replaced file does not go to the Recycle Bin."
                                : "{0} ({1}) in {2} is replaced by the file you copy there. A replaced file does not go to the Recycle Bin."
                            : move ? "{0} ({1}) in {2} are replaced by the files you move there. A replaced file does not go to the Recycle Bin."
                                : "{0} ({1}) in {2} are replaced by the files you copy there. A replaced file does not go to the Recycle Bin."),
                            ToolList.Count(plan.Replaced, "file", "files"), Format.Bytes(plan.ReplacedBytes), target), Words.Get("Replace"), danger: true))))
                    return;

                watch.Restart();
                var progress = new CopyProgress();
                Flow.Visibility = Visibility.Visible;
                using var busy = _main.ShowBusy("copy", doing, stop.Cancel, Words.Get("Stop"), holdsResults: false, pause: pause, transfer: this);
                busy.VerifyAfter.Begin(progress, move, verify);
                // more than one item: each can be held back or removed while the others go on
                BusyItem[] rows = null;
                if (batch.Length > 1)
                {
                    var list = items = new CopyItems(plan, picked);
                    rows = batch.Select((item, k) => new BusyItem(k, item.Name, item.Path, item.IsFolder)).ToArray();
                    void Changed() { ShowItems(rows, list, progress, move); busy.ItemsShown(); }
                    busy.ShowItems(rows, (row, hold) => { list.Set(row.Index, hold ? CopyItems.Held : CopyItems.Going); Changed(); },
                        row => { list.Set(row.Index, CopyItems.Off); Changed(); });
                }
                int ticks = 0;
                var recent = new CopyStatus.Recent();
                using (Every(150, () =>
                {
                    busy.VerifyAfter.Refresh();
                    var sample = CopyStatus.Read(plan, progress, watch.Elapsed - pause.Held, recent);
                    string folder = progress.Folder();
                    // (the items' lines read the plan's results: three times a second is enough for them)
                    if (rows != null && ticks++ % 2 == 0)
                    {
                        ShowItems(rows, items, progress, move);
                        busy.ItemsShown();
                    }
                    busy.Update(sample.Title, sample.Fraction, folder == null ? sample.Count : sample.Count + "\n" + folder, sample.Speed, progress.Phase == 1 ? sample.Rate : 0);
                }))
                    result = await Task.Run(() =>
                    {
                        // (as chosen until now: its box can be clicked before the copy begins)
                        if (!move) verify = progress.ToBeChecked;
                        bool each = move ? verify : progress.ChecksEach(plan.Replaced != 0);
                        var done = WorkPause.Run(pause, () =>
                            CopyRun.Run(plan, new CopyOptions { Move = move, RecordUndo = recordUndo, Verify = each, SkipMoveVerification = move && !verify,
                                SkipMoveFlush = skipFlush, Items = items,
                                FileLimit = Settings.Current.CopyThreads,
                                SourcePrepared = prepared, AllowWriteBehind = !move && !verify && (!wait || fast), NameAtOnce = !verify && !wait, Pause = pause },
                                stop.Token, progress));
                        CopyHistory.Record(done, picked, plan.Target, "page", CopyHistory.Replaced(plan), watch.Elapsed - pause.Held);
                        return done;
                    });
                outcome = await Task.Run(() =>
                {
                    var said = Result(result, plan, batch, items, watch.Elapsed - pause.Held, out finished, out _left);
                    if (move)
                    {
                        finished = ToolList.NoLongerThere(batch).ToList();
                        _left.ExceptWith(finished.Select(item => item.Path));
                    }
                    if (_left.Count > 0)
                    {
                        rest = plan.Rest((d, part, i) => items?.StateOf(d, part, i) == CopyItems.Off);
                        if (rest.Files < result.Failed) rest.Files = 0;   // (not only files: they are counted as the items they are)
                    }
                    // A merge can write into existing directories several levels below the destination.
                    // Use the plan's actual folders, including renamed targets, without revisiting the source.
                    for (int d = 0; d < plan.Folders; d++)
                    {
                        int parent = plan.Parent[d];
                        bool gone = move && result.GoneFolders[d];
                        bool made = result.NewFolders[d] || gone && (plan.FolderFlags[d] & CopyPlan.FolderWhole) != 0;
                        // One new or removed branch is covered by the first existing parent.
                        if (made && (parent < 0 || !result.NewFolders[parent])) changed.Add(plan.To[d]);
                        if (gone && (parent < 0 || !result.GoneFolders[parent])) changed.Add(plan.From[d]);
                        if (plan.Count[d] == 0 || made && (!move || gone)) continue;
                        var part = plan.Parts[plan.PartOf[d]];
                        for (int i = plan.First[d], end = i + plan.Count[d]; i < end; i++)
                        {
                            byte state = part.Result[i];
                            if (state == CopyPlan.Pending || state == CopyPlan.Skipped) continue;
                            if (!made) changed.Add(plan.To[d]);
                            if (!move || gone) break;
                            if (state != CopyPlan.Moved) continue;
                            changed.Add(plan.From[d]);
                            break;
                        }
                    }
                    return said;
                });
                if (result.UndoKey != null) _undo = Path.Combine(OrganizeRun.LogFolder, result.UndoKey + ".log");
                if (result.Unconfirmed != null) _ = ConfirmWrites(result.Unconfirmed, result.DiskSenders);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                if (!_main.IsClosed) _main.Toast(move ? Words.Get("Stopped. Nothing was moved.") : Words.Get("Stopped. Nothing was copied."), kind: NoteKind.Done);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                if (!_main.IsClosed) Dialogs.Info(_main, move ? Words.Get("This cannot be moved") : Words.Get("This cannot be copied"), CopyStatus.Reason(ex.Message));
            }
            catch (Exception ex)
            {
                if (!_main.IsClosed) Dialogs.Info(_main, move ? Words.Get("The move was interrupted") : Words.Get("The copy was interrupted"), ex.Message);
            }
            finally
            {
                Flow.Visibility = Visibility.Collapsed;
                _batch = null;
                _jobTarget = null;
                _reads = _writes = null;
                _stop = null;
                Picked.Locked = false;
                LockStrip(false);
                if (result != null)
                {
                    // what is done leaves the list, with what was chosen in its folders; what is not stays, to be tried
                    // again, and so does an item removed while it ran
                    var done = new HashSet<Item>(finished);
                    var folders = ToolList.Folders(done, StringComparer.OrdinalIgnoreCase);
                    LeaveList(chosen.Where(item => done.Contains(item) || ToolList.Inside(item.Path, folders)));
                    bool changedSources = move && result.Moved + result.Removed + result.FoldersMoved + result.FoldersRemoved > 0;
                    if (changedSources || result.Files + result.FoldersMade > 0)
                    {
                        if (changed.Count == 0)
                        {
                            changed.Add(target);
                            if (changedSources) changed.UnionWith(finished.Select(item => item.Path));
                        }
                        _main.RefreshAfterFileChanges(changed);
                    }
                }
                if (!_main.IsClosed)
                {
                    _drives.Forget();
                    _runs = null;
                    var taken = _taken;
                    ListAgain(choice: outcome == null);
                    if (outcome != null) Show(outcome, target, rest);
                    _taken = _undo == null ? null : taken;
                }
                _main.TransferEnded(this);
            }
        }

        /// <summary>What goes where and how stays as it is while it runs; Stop, on the button that started it, does not.</summary>
        void LockStrip(bool locked)
        {
            foreach (UIElement part in Before.Children)
                if (part != Go) part.IsEnabled = !locked;
        }

        void LeaveList(IEnumerable<Item> done)
        {
            var items = done.ToArray();
            if (Picked.Scanned is ScanFiles scan)
            {
                scan.Remove(items);
                if (scan.Empty) Picked.Scanned = null;
            }
            else _taken = ToolList.TakeOff(_queue, items);
        }

        /// <summary>Each item's line on the progress card: waiting, how far it got, held back, done or removed.</summary>
        static void ShowItems(BusyItem[] rows, CopyItems items, CopyProgress progress, bool move)
        {
            // once the copies are made, what is left to do (dates, removing originals, checks) is the whole run's
            bool finishing = progress.Phase >= 2;
            string of = Words.Get("of"), waits = Words.Get("Waiting"), finished = Words.Get("Done");
            var now = progress.InFlight();
            foreach (var row in rows)
            {
                int k = row.Index;
                if (!items.Planned(k)) { row.Show(Words.Get(move ? "Not moved" : "Not copied"), "Failed", -1, true); continue; }
                var (files, bytes, doneFiles, doneBytes, failed) = items.Progress(k);
                if (items.State(k) == CopyItems.Off)
                {
                    string left = doneFiles == 0 ? Words.Get("Removed") : Words.Get("Removed") + ", " +
                        string.Format(Words.Get(move ? "{0} moved" : "{0} copied"), Format.Bytes(doneBytes));
                    row.Show(left, "Off", -1, true);
                    continue;
                }
                if (doneFiles >= files && (files > 0 || finishing))
                {
                    if (failed == 0 && items.FolderFailed(k)) row.Show(Words.Get(doneFiles > 0 ? "In part" : move ? "Not moved" : "Not copied"), "Failed", -1, true);
                    else if (failed == 0) row.Show(finished, "Done", 1, true);
                    else row.Show(string.Format(Words.Get(move ? "{0} not moved" : "{0} not copied"), ToolList.Count(failed, "file", "files")), "Failed", 1, true);
                    continue;
                }
                bool held = items.State(k) == CopyItems.Held, writes = now.TryGetValue(k, out long writing);
                if (!held && !writes && doneFiles == 0) { row.Show(waits, "", -1, false, finishing); continue; }
                long at = doneBytes + writing;
                double fraction = bytes > 0 ? Math.Min(1, at / (double)bytes) : 0;
                string amount = $"{Format.Bytes(at)} {of} {Format.Bytes(bytes)}";
                row.Show(held ? Words.Get("Paused") + ", " + amount : amount, held ? "Held" : "", fraction, false, finishing);
            }
        }

        /// <summary>
        /// Fast copy is for those who chose in Settings to wait for the drive: every other copy already finishes early.
        /// (Its style shows it for a copy without verification.)
        /// </summary>
        internal static void OfferFastCopy(System.Windows.Controls.CheckBox box)
        {
            if (Settings.Current.CopyWaitForDrive) box.ClearValue(VisibilityProperty);
            else
            {
                box.IsChecked = false;
                box.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>A copy that finished early: its files are sent to the drive (WriteCheck), and those it refuses named.</summary>
        async Task ConfirmWrites(List<string> files, int diskSenders)
        {
            var failed = await WriteCheck.Start(files, diskSenders);
            if (failed.Count == 0 || _main.IsClosed) return;
            var (summary, details) = CopyStatus.Unwritten(failed);
            Dialogs.Info(_main, summary, details, review: true);
        }

        internal static IDisposable Every(int milliseconds, Action tick)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += (s, e) => tick();
            timer.Start();
            return new Ticking(timer);
        }

        sealed class Ticking : IDisposable
        {
            readonly DispatcherTimer _timer;
            internal Ticking(DispatcherTimer timer) => _timer = timer;
            public void Dispose() => _timer.Stop();
        }
    }
}
