using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The Rename page: renaming what is listed, and putting the old names back.
    public partial class RenameView
    {
        /// <summary>What the last run did, while the rows show it - with the runs that went on from it.</summary>
        sealed class Outcome
        {
            internal int Count, Folders, Failed;
            /// <summary>What its button takes: the names not begun, and those that were refused.</summary>
            internal int Left, LeftFolders;
            internal TimeSpan Time;
            internal bool Stopped, Rights;   // (Rights: an administrator may rename what was refused)
            internal string Error;
            /// <summary>What has its new name left the list, so the rules meet only the others.</summary>
            internal bool FinishedGone;

            /// <summary>The names a run was given and did not change, in its order.</summary>
            internal int[][] Rest;
        }

        Outcome _done;
        readonly List<string> _logs = new List<string>();   // the last run made here and those it went on from, while they can be undone
        int _undoCount, _undoFolders;
        CancellationTokenSource _run;
        WorkPause _pause;
        OrganizeRun.Progress _progress;
        Loading _runBar;
        int _progressTotal;
        string _progressWhat = "";

        /// <summary>
        /// Return to the current names with the same rules. A stopped run leaves out the
        /// finished names. A new pass over finished names needs a fresh preview first.
        /// </summary>
        void LeaveResult()
        {
            _only = Only.All;
            if (LeftOthers) Change((list, ct) => list);
            else ShowNow();
        }

        void Back_Click(object sender, RoutedEventArgs e)
        {
            LeaveResult();
            FocusRow(0);
        }

        /// <summary>The run on show was stopped: some names are finished, and the others have not had theirs.</summary>
        bool LeftOthers => _done?.Stopped == true && _done.Count > 0;

        /// <summary>The names a run finished, by their number in the list.</summary>
        static int[] Finished(FileState[] state) => Enumerable.Range(0, state.Length).Where(i => state[i] == FileState.Renamed).ToArray();

        bool _previewAgain;

        void StartOver_Click(object sender, RoutedEventArgs e)
        {
            if (_done == null || Working) return;
            NameFilter.Clear();
            Clear_Click(sender, e);
        }

        void Admin_Click(object sender, RoutedEventArgs e) => QueueList.AskForRights(_main);

        // The order already holds every rename, as it will be done. Only index the ends
        // of the folders so a review of millions of files doesn't copy every row.
        static ReviewTable.Items ReviewNames(RenamePlan plan, int[][] order, out List<string> places)
        {
            var ends = new int[order.Length];
            places = new List<string>();
            int count = 0;
            for (int f = 0; f < ends.Length; f++)
            {
                if (order[f] != null)
                {
                    count += order[f].Length;
                    places.Add(plan.List.Folders[f].Path);
                }
                ends[f] = count;
            }
            ReviewTable.Row RowAt(int row)
            {
                int lo = 0, hi = ends.Length - 1;
                while (lo < hi)
                {
                    int mid = lo + (hi - lo) / 2;
                    if (ends[mid] <= row) lo = mid + 1;
                    else hi = mid;
                }
                int i = order[lo][row - (lo > 0 ? ends[lo - 1] : 0)];
                return new ReviewTable.Row(plan.List.PathOf(i), plan.List.IsDirectory(i), plan.NewName[i]);
            }
            return new ReviewTable.Items(count, RowAt, Words.Get("New name"), detailIsSize: false);
        }

        async void Rename_Click(object sender, RoutedEventArgs e)
        {
            var plan = _shown;
            var before = _done;   // its button goes on with what that run left
            if (_running || _filtering || _filterProblem != null || plan == null || _changing > 0 || _planning || _planHeld || _unfinished) return;
            if (before == null)
            {
                if (!ReferenceEquals(plan.List, _list)) return;
                if (plan.Problem == null && (plan.Pending > 0 || _previewAgain && plan.CanApply))
                {
                    _previewAgain = false;
                    Replan(readAll: true);
                    return;
                }
                if (!plan.CanApply) return;
            }
            else if (before.Left == 0) return;
            string what = before == null ? Items(plan.Ready, plan.DirectoriesReady) : Items(before.Left, before.LeftFolders);
            var (list, order, shown) = (plan.List, before?.Rest ?? plan.Order, _list);
            Busy(Words.Get("Checking items to rename"), 0, quiet: true);
            _main.EndUndo(ToolList.Cleared);   // (it would bring a cleared list back in the middle of the work)
            using var turn = _main.ScheduleWork("rename", string.Format(Words.Get("Renaming {0}"), what), _run.Token, resource: MainWindow.WorkResource.FileChanges, places: () =>
            {
                var places = new WorkPlaces();
                for (int f = 0; f < order.Length; f++)
                    if (order[f] != null) places.Writes(list.Folders[f].Path, through: true);
                return places;
            }, shows: true);
            if (turn.Waiting)
            {
                ShowBusy();
                Tell(Words.Get("Queued"));
            }
            void Leave()
            {
                Idle();
                // An undo, a folder read or an edit while checking can change which names are in the preview.
                if (!ReferenceEquals(_list, shown) || _editedWhileChecking || before == null && !Current)
                {
                    if (!_run.IsCancellationRequested) _main.Toast(Words.Get("Nothing was renamed"));
                    SetList(_list, sameFiles: true);
                }
                else CheckBehind();   // (it was ended for the run)
            }
            if (!await turn.Ready || _run.IsCancellationRequested) { Leave(); return; }
            if (before == null)   // (else the names are those agreed on before, and each is looked at as it is renamed)
            {
                plan = await Confirmed(plan);
                if (plan?.CanApply == false) _main.Toast(Words.Get("Nothing was renamed"));   // (the list says what the disk has instead)
                if (plan == null || !plan.CanApply || _run.IsCancellationRequested) { Leave(); return; }
            }
            int total = before?.Left ?? plan.Ready;
            string targetCount = before == null ? Items(total, plan.DirectoriesReady) : what;
            var items = ReviewNames(plan, before?.Rest ?? plan.Order, out var places);
            string title = string.Format(Words.Get("Renamed {0} in {1}"), targetCount,
                places.Count == 1 ? places[0] : string.Format(Words.Get("{0} locations"), places.Count.ToString("N0")));
            if (!await _main.AnswerOn("rename", stopped: _run.Token) || !ReferenceEquals(_list, shown) || _editedWhileChecking) { Leave(); return; }
            // nothing has begun: behind the question the page is as it was
            _quiet = true;
            ShowState();
            if (!Dialogs.Confirm(Window.GetWindow(this), string.Format(Words.Get("Rename {0}?"), targetCount),
                Words.Get("Each item gets the new name shown next to it. Undo restores the old names."), string.Format(Words.Get("Rename {0}"), targetCount),
                review: true, items: items))
            { Leave(); return; }
            (_progressTotal, _progressWhat) = (total, Words.Get("Renaming"));
            ShowBusy();
            using var loading = Loading.Begin(this, string.Format(Words.Get("Renaming {0}"), targetCount), report: false);
            _runBar = loading;
            _progressTimer.Start();
            ShowProgress();
            var done = new Outcome();
            string log = null;
            var pause = _pause;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var protect = Protect().Folders;
            try
            {
                log = await Task.Run(() => WorkPause.Run(pause, () =>
                {
                    if (before != null) RenameRun.Again(plan, before.Rest);
                    return RenameRun.Apply(plan, title, _progress, _run.Token, protect);
                }));
            }
            catch (Exception ex) { App.WriteCrash("rename", ex); done.Error = CopyStatus.Reason(ex.Message); }
            done.Time = OrganizeRun.TimeOf(log, pause.Held) ?? pause.Without(clock.Elapsed);
            if (before != null) done.Time += before.Time;
            Count(plan, done);
            if (done.Failed > 0 || done.Error != null)
            {
                string said = done.Error == null ? string.Format(Words.Get("{0} could not be renamed"), done.Failed.ToString("N0")) : string.Format(Words.Get("Stopped by an error: {0}"), done.Error);
                ErrorLog.Add("rename", said, Enumerable.Range(0, plan.State.Length).Where(i => plan.State[i] == FileState.Failed).Select(i => (plan.List.PathOf(i), Reason(plan.Note[i]))), done.Failed);
            }
            if (log != null)
            {
                if (before == null) _logs.Clear();
                _logs.Add(log);
                (_undoCount, _undoFolders) = (done.Count, done.Folders);
            }
            // Rename always stays in the parent. Even for nested renames, the outermost parent
            // covers both the old and new paths, so other drives do not need to be checked.
            if (_progress.Done > 0) NoteScan(places);
            ShowDone(plan, done);
            // (on another page by now: a short notice of it there, with Undo on it)
            if (log != null && !IsVisible) _main.Toast(SayRenamed(done), Words.Get("Undo"), () => Undo_Click(null, null), kind: NoteKind.Done);
        }

        // What became of each name, over this run and those it went on from.
        void Count(RenamePlan plan, Outcome done)
        {
            var state = plan.State;
            bool begun = true;
            for (int i = 0; i < state.Length; i++)
                switch (state[i])
                {
                    case FileState.Renamed:
                        done.Count++;
                        if (plan.List.IsDirectory(i)) done.Folders++;
                        break;
                    case FileState.Failed:
                        done.Failed++;
                        if (!Elevation.IsAdministrator) done.Rights |= Elevation.Lacks(plan.Note[i]);
                        break;
                    case FileState.Ready:
                    case FileState.Numbered:
                        begun = false;
                        break;
                }
            done.Stopped = _run.IsCancellationRequested && !begun;
            // (where folders have new names, what was refused inside one is no longer where this plan has it)
            if (begun && (done.Failed == 0 || plan.DirectoriesReady > 0)) return;
            done.Rest = RenameRun.Left(plan, refused: plan.DirectoriesReady == 0);
            foreach (var names in done.Rest)
                foreach (int i in names ?? Array.Empty<int>())
                {
                    done.Left++;
                    if (plan.List.IsDirectory(i)) done.LeftFolders++;
                }
        }

        static string SayRenamed(Outcome done) => (done.Stopped ? Words.Get("Stopped.") + " " : "") +
            (done.Count > 0 ? string.Format(Words.Get("Renamed {0}"), Items(done.Count, done.Folders)) : Words.Get("Nothing was renamed"));

        /// <summary>
        /// The names to give, once the disk is as the list says in every folder where one changes: from Windows' record of
        /// changes in a moment, else from the folders themselves. What differs is taken over and the names are worked out
        /// again, so what is reviewed is what will be done. Null: stopped, or it could not be found out.
        /// </summary>
        async Task<RenamePlan> Confirmed(RenamePlan plan)
        {
            StopCheck();
            await _lastCheck;
            var list = _list;
            var protect = Protect();
            var ct = _run.Token;
            var pause = _pause;
            try
            {
                while (true)
                {
                    var read = _confirming = new RenameList.ImportProgress();
                    if (!_progressTimer.IsEnabled) _progressTimer.Start();
                    var at = plan;
                    if (!ReferenceEquals(at.List, list) || !ReferenceEquals(list, _list)) return null;
                    if (at.Edits == list.Edits && !await Task.Run(() => WorkPause.Run(pause, () => list.Confirm(at, protect.Files, protect.Folders, ct, read)))) return plan;
                    var (rules, clash, included) = (Rules.Select(r => r.Copy()).ToList(), _clash, _included);
                    if (included != null)
                    {
                        // Even an unchanged count can mean a different set. Show that preview before taking a new request.
                        var filter = NameFilter.ReadQuery();
                        var heads = Headings(list);
                        if (!await Task.Run(() => Same(included, Matching(list, heads, filter, ct)), ct)) return null;
                    }
                    plan = await Task.Run(() => RenamePlan.Make(list, rules, clash, ct, included, Words.Get));
                    _shown = plan;
                    _shownVersion++;
                    ShowRows();
                }
            }
            catch (OperationCanceledException) { return null; }
            catch (Exception ex)
            {
                App.WriteCrash("rename confirm", ex);
                _main.Toast(string.Format(Words.Get("The items could not be read: {0}"), CopyStatus.Reason(ex.Message)), kind: NoteKind.Failure);
                return null;
            }
            finally
            {
                _confirming = null;
                _progressTimer.Stop();
                _main.ShowToolActivity(this, "rename", null);
            }
        }

        RenameList.ImportProgress _confirming;

        // The list from now on has the new names; the rows show the run: the old name, the new one, how it went. What failed comes first.
        void ShowDone(RenamePlan plan, Outcome done)
        {
            _list = plan.List.Renamed(plan);
            _done = done;
            _only = Only.All;
            _shownVersion++;
            ShowRows(sameFiles: false);
            Idle();
            if (done.Failed == 0) return;
            _sort.Set("state", false);
            SortBy("state", false);
        }

        async void Undo_Click(object sender, RoutedEventArgs e)
        {
            var logs = _logs.ToArray();
            if (logs.Length == 0 || _running || _changing > 0) return;
            Busy(Words.Get("Putting the old names back"), _undoCount, quiet: true);
            string title = string.Format(Words.Get("Renamed {0}"), Items(_undoCount, _undoFolders));
            // (nothing is asked unless later changes go back too, or something has to stay)
            var ways = await UndoRuns.Agree(_main, logs, title, _undoCount, _undoFolders, ask: false);
            if (ways == null || _run.IsCancellationRequested) { Idle(); return; }
            ShowBusy();
            using var turn = _main.ScheduleWork("rename", Words.Get("Restoring original names"), _run.Token, resource: MainWindow.WorkResource.FileChanges,
                places: () => OrganizeRun.Places(logs.SelectMany((log, k) => UndoRuns.Way.Files(log, ways[k].Steps)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()), shows: true);
            if (turn.Waiting) Tell(Words.Get("Queued"));
            if (!await turn.Ready || _run.IsCancellationRequested) { Idle(); return; }
            if (turn.Waited && (ways = await UndoRuns.Agree(_main, logs, title, _undoCount, _undoFolders, ask: false, agreed: ways)) == null) { Idle(); return; }
            using var loading = Loading.Begin(this, Words.Get("Restoring original names"), report: false);
            _runBar = loading;
            _progressTimer.Start();
            ShowProgress();
            var problems = new List<string>();
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int back = 0;
            var pause = _pause;
            try
            {
                await Task.Run(() => WorkPause.Run(pause, () =>
                {
                    // the last first: it may have named the folder that the names of the one before are in
                    for (int k = logs.Length; k-- > 0 && !_run.IsCancellationRequested;)
                    {
                        List<string> found;
                        if (ways[k].Steps == null) back += OrganizeRun.Undo(logs[k], _progress, _run.Token, out found);
                        else back += OrganizeRun.Undo(k == logs.Length - 1 ? ways[k].Steps : OrganizeRun.FindWayBack(logs[k], _run.Token, look: false), _progress, _run.Token, out found);
                        problems.AddRange(found);
                        changed.UnionWith(_progress.Folders());
                    }
                }));
            }
            catch (OperationCanceledException) when (_run.IsCancellationRequested) { }
            catch (Exception ex) { problems.Add(ex.Message); }
            var known = new HashSet<string>(ways.Where(way => way.Steps != null).SelectMany(way => way.Steps.Problems));
            int stayed = problems.RemoveAll(known.Contains);   // (said before it began)
            problems = problems.Distinct().ToList();
            Idle();
            _logs.RemoveAll(log => !System.IO.File.Exists(log));   // (undone: the others are kept, for another try)
            bool whole = _logs.Count == 0;
            string names = Items(back, _undoFolders == 0 ? 0 : _undoFolders == _undoCount ? back : -1);
            _undoCount = Math.Max(0, _undoCount - back - _progress.AlreadyBack);
            if (back > 0) NoteScan(changed);   // only the folders it changed are read again
            if (whole) { _done = null; _previewAgain = false; }   // the old names again, and what the rules make of them
            ShowNow();
            if (problems.Count > 0)
                Dialogs.UndoProblems(Window.GetWindow(this), back, _progress.AlreadyBack, problems.ConvertAll(CopyStatus.Reason));
            else if (_progress.AlreadyBack > 0) _main.Toast(string.Format(Words.Get("Restored {0}. {1} already in place."), back.ToString("N0"), _progress.AlreadyBack.ToString("N0")), kind: NoteKind.Done);
            else if (stayed > 0) _main.Toast(string.Format(Words.Get("{0} restored, {1} left"), names, stayed.ToString("N0")), kind: NoteKind.Done);
            else _main.Toast(string.Format(Words.Get("Old names restored: {0}"), names), kind: NoteKind.Done);
        }

        /// <summary>A run is still looked at or asked about: the page stays as it was, and only takes no other work.</summary>
        bool _quiet, _editedWhileChecking;
        readonly System.Diagnostics.Stopwatch _busyFor = new System.Diagnostics.Stopwatch();

        bool Working => _running && !_quiet;

        /// <summary>While files are renamed or put back: the rules and the list wait, the strip shows how far it is, with Pause and Stop.</summary>
        void Busy(string what, int total, bool quiet = false)
        {
            _addingStopped = false;
            (_running, _quiet) = (true, quiet);
            _editedWhileChecking = false;
            _busyFor.Restart();
            _run = new CancellationTokenSource();
            _pause = new WorkPause();
            _progress = new OrganizeRun.Progress();
            _progressTotal = total;
            _progressWhat = what;
            if (!quiet) ShowBusy();
        }

        void ShowBusy()
        {
            _quiet = false;
            Offer.Visibility = Visibility.Collapsed;
            Progress.IsIndeterminate = _progressTotal == 0;
            Progress.Value = 0;
            Tell(_progressWhat + "…");
            ToolList.ShowPause(PauseBtn, false);
            StopBtn.IsEnabled = PauseBtn.IsEnabled = true;
            ShowState();
        }

        void Idle()
        {
            _progressTimer.Stop();
            _runBar = null;
            _main.ShowToolActivity(this, "rename", null);
            _running = false;
            ShowState();
        }

        void Pause_Click(object sender, RoutedEventArgs e)
        {
            if (!_running || _run.IsCancellationRequested) return;
            _pause.Set(!_pause.Paused);
            ShowProgress();
        }

        void Stop_Click(object sender, RoutedEventArgs e)
        {
            if (!_running) { Replan(); return; }   // (the full preview: back to a few examples)
            StopRun();
        }

        void StopRun()
        {
            StopBtn.IsEnabled = PauseBtn.IsEnabled = false;
            _run.Cancel();
            _pause.Set(false);
            ShowProgress();
        }

        void ShowProgress()
        {
            if (!_running || _progress == null) return;
            if (_quiet)
            {
                if (_busyFor.ElapsedMilliseconds < 300) return;   // (most checks are over by then: the page does not flicker)
                ShowBusy();
            }
            if (_confirming is RenameList.ImportProgress looking)
            {
                int read = Volatile.Read(ref looking.FoldersRead), of = Volatile.Read(ref looking.FoldersTotal);
                Progress.IsIndeterminate = of == 0;
                Progress.Value = of == 0 ? 0 : (double)read / of;
                ToolList.ShowPause(PauseBtn, _pause.Paused);
                string step = of == 0 ? Words.Get("Checking items to rename") + "…" : string.Format(Words.Get("Checking folders, {0} of {1}"), read.ToString("N0"), of.ToString("N0"));
                Tell(_run.IsCancellationRequested ? Words.Get("Stopping…") : _pause.Paused ? string.Format(Words.Get("Paused. {0}"), step) : step,
                    tip: Words.Get("Checks whether the disk still matches the list before anything is renamed."));
                _main.ShowToolActivity(this, "rename", step, StopRun, _run.IsCancellationRequested,
                    fraction: of == 0 ? -1 : Progress.Value, pause: _pause);
                return;
            }
            int count = _progress.Done + _progress.Failed;
            bool paused = _pause?.Paused == true;
            string doing = _progressTotal > 0 ? $"{_progressWhat}: {string.Format(Words.Get("{0} of {1}"), count.ToString("N0"), _progressTotal.ToString("N0"))}" : $"{_progressWhat}: {count:N0}";
            double fraction = _progressTotal > 0 ? count / (double)_progressTotal : -1;
            string time = _runBar?.Report(fraction, paused ? Words.Get("Paused") : _progressWhat);
            if (!string.IsNullOrEmpty(time) && !paused && !_run.IsCancellationRequested) doing += ", " + time;
            Progress.Value = Math.Max(0, fraction);
            Tell(_run.IsCancellationRequested ? Words.Get("Stopping…") : paused ? string.Format(Words.Get("Paused. {0}"), doing) : doing, tip: _progress.Current);
            ToolList.ShowPause(PauseBtn, paused);
            _main.ShowToolActivity(this, "rename", doing, StopRun, _run.IsCancellationRequested,
                fraction: fraction, pause: _pause);
        }

        /// <summary>Collect the locations affected by Rename and Undo until the page is left.</summary>
        void NoteScan(IEnumerable<string> folders)
        {
            _scanStale = true;
            _staleFolders.UnionWith(folders);
            if (!IsVisible) Left();   // the page was left while it was still renaming: the scan follows now
        }
    }
}
