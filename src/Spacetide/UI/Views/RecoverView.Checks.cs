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
using Spacetide.Core.Recover;

namespace Spacetide.UI.Views
{
    public partial class RecoverView
    {
        MainWindow.WorkSlot _checkTurn;
        // the Pause of the running checks (their row in the footer): held, every checker waits before its next file
        WorkPause _checkPause;
        bool _automaticChecks, _checkFilterDirty;
        readonly Stopwatch _filterRefreshClock = Stopwatch.StartNew();
        long _nextFilterRefresh;
        static int CheckSlots => Math.Max(2, DeletedSearch.Checkers);
        readonly SemaphoreSlim _checkSlots = new SemaphoreSlim(CheckSlots);
        readonly DispatcherTimer _checkRefresh = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        readonly Dictionary<(RecoverySource, int), RecoverRow> _listedRows = new Dictionary<(RecoverySource, int), RecoverRow>();

        void Check_Click(object sender, RoutedEventArgs e)
        {
            if (_demo || !CanStartCheck) return;
            StartCheck(PickedRows().Where(r => r.State == RecoverState.NotChecked).ToList());
        }

        bool CanStartCheck => _scanStop == null ? _work.IsCompleted : _scanResultsReady && !_scanStop.IsCancellationRequested;

        void StopChecks()
        {
            _automaticChecks = false;
            _freeStop?.Cancel();
            foreach (var source in _sources) source.PriorityChecks.Clear();
            _checking?.Cancel();
            _checkPause?.Set(false);
            RefreshChecks();
        }

        void StartCheck(List<RecoverRow> rows)
        {
            if (!CanStartCheck || !_checkTask.IsCompleted && _checking?.IsCancellationRequested == true) return;
            foreach (var group in rows.Where(r => r.File >= 0 || r.Deletion >= 0).GroupBy(r => r.Source))
            {
                foreach (var row in group) group.Key.PriorityChecks.Enqueue(row.Key);
                StartSourceChecks(group.Key);
            }
        }

        void StartSourceChecks(RecoverySource source)
        {
            if (!source.CheckTask.IsCompleted || _detached || source.Search == null) return;
            if (_checkTask.IsCompleted)
            {
                _checkTurn?.Dispose();
                _checking?.Dispose();
                _checking = new CancellationTokenSource();
                if (_checkPause != null) _checkPause.Changed -= CheckPauseChanged;
                _checkPause = _searchPause ?? new WorkPause();
                _checkPause.Changed += CheckPauseChanged;
                _checkTurn = _scanStop == null
                    ? _main.ScheduleWork("recover", Words.Get("Check deleted files"), _checking.Token, pause: _checkPause)
                    : null;
            }
            source.CheckTask = CheckSource(source, _checking.Token);
            _checkTask = Task.WhenAll(_sources.Select(s => s.CheckTask));
            _checkRefresh.Start();
            UpdateBar();
        }

        void CheckPauseChanged() => Dispatcher.BeginInvoke(new Action(RefreshChecks));

        void ShowDriveStep(DriveSearch run) =>
            run.Show(_checkPause?.Paused == true, _checking?.IsCancellationRequested == true || !_automaticChecks && run.Source.CheckTask.IsCompleted);

        // Only the dispatcher owns cursors, selections and results. Workers receive a bounded batch
        // of record numbers, never a list of every file on the drive.
        bool NextCheck(RecoverySource source, out int key)
        {
            int files = source.Candidates.Count;
            while (true)
            {
                if (source.PriorityChecks.Count > 0) key = source.PriorityChecks.Dequeue();
                else if (_automaticChecks && source.CheckPosition < files + source.Gone.Count)
                {
                    int pos = source.CheckPosition++;
                    key = pos < files ? source.Candidates[pos] : -2 - source.Gone[pos - files];
                }
                else { key = 0; return false; }
                if (source.HasOutcome(key) || !source.Checking.Add(key)) continue;
                source.SetState(key, RecoverState.Checking);
                return true;
            }
        }

        async Task CheckSource(RecoverySource source, CancellationToken token)
        {
            int previous = source.CheckedCount;
            var pause = _checkPause;
            var found = source.Search;
            var files = found.Files;
            bool Read(long cluster, int count, byte[] buffer)
            {
                token.ThrowIfCancellationRequested();
                return found.Read(cluster, count, buffer);
            }
            async Task Worker()
            {
                // Tiny files already held in their records can share a dispatch. A file that
                // needs the disk gets its own turn, so other drives and selected files can get in.
                var keys = new int[64];
                var results = new Recovery.Outcome[keys.Length];
                while (!token.IsCancellationRequested)
                {
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    await _checkSlots.WaitAsync(token);
                    int count = 0, start = source.CheckPosition;
                    try
                    {
                        while (!token.IsCancellationRequested && count < keys.Length && NextCheck(source, out int key))
                        {
                            keys[count++] = key;
                            if (_listedRows.TryGetValue((source, key), out var row)) row.Set(RecoverState.Checking);
                            if (key < 0 || files.Data[key] == DeletedFiles.Clusters) break;
                        }
                        if (count == 0) return;
                        await Task.Run(() =>
                        {
                            for (int i = 0; i < count && !token.IsCancellationRequested; i++)
                            {
                                // (between files: a read of the drive is never left half done)
                                pause.Wait(token);
                                if (token.IsCancellationRequested) break;
                                int key = keys[i];
                                try
                                {
                                    results[i] = key >= 0 ? Recovery.Examine(files, key, found.ClusterSize, Read, found.InUse, found.Points, token)
                                                          : Recovery.ExamineGone(files, -2 - key, found.Points);
                                }
                                // (any error but a stop: one left unanswered was handed to every checker in turn, and ended them all)
                                catch (Exception ex) when (!(ex is OperationCanceledException))
                                {
                                    results[i] = new Recovery.Outcome { Proof = Proof.NotRead, What = ex.Message };
                                }
                            }
                        });
                    }
                    finally
                    {
                        _checkSlots.Release();
                        bool filtered = ShowDeleted.IsChecked == true && OrderedByState && OnResultDrive(source);
                        for (int i = 0; i < count; i++)
                        {
                            int key = keys[i];
                            source.Checking.Remove(key);
                            _listedRows.TryGetValue((source, key), out var row);
                            var result = results[i];
                            if (result == null)
                            {
                                // A stop can interrupt any lane. Resume from the earliest unfinished batch.
                                source.CheckPosition = Math.Min(source.CheckPosition, start);
                                source.SetState(key, RecoverState.NotChecked);
                                row?.Set(RecoverState.NotChecked);
                                continue;
                            }
                            source.RememberCheck(key, result);
                            results[i] = null;
                            if (row != null) Said(row, result);
                            if (filtered && !_checkFilterDirty &&
                                (row != null || (InDateRange(key < 0 ? files.Journal.Time[-2 - key] : files.DeletedOrModified(key)) &&
                                                 Wanted(source.StateOf(key)))))
                                _checkFilterDirty = true;
                        }
                    }
                }
            }
            // Reserve capacity for drives still scanning. A slow read on this drive must
            // leave another ready drive room to start, even before that read returns.
            int drives = _sources.Length, slots = CheckSlots;
            int workers = Math.Max(1, slots / drives + (Array.IndexOf(_sources, source) < slots % drives ? 1 : 0));
            using var history = new ScanHistory.BackgroundRun("Check deleted files", string.Join("|", source.Paths));
            try
            {
                if (_checkTurn != null && !await _checkTurn.Ready) { _automaticChecks = false; await history.FinishAsync("Stopped", "Removed from queue."); return; }
                await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => Worker()));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { await history.FinishAsync("Failed", ex.Message); throw; }
            finally
            {
                await history.FinishAsync(token.IsCancellationRequested ? "Stopped" : "Completed", $"{source.CheckedCount - previous:N0} files");
                _ = Dispatcher.BeginInvoke(new Action(RefreshChecks), DispatcherPriority.Background);
            }
        }

        /// <summary>What a check finds can change which files are listed, or where they stand.</summary>
        bool OrderedByState => StateAll.IsChecked != true || _sort.Key == "state";

        void RefreshChecks()
        {
            if (_checkTask.IsCompleted)
            {
                _checkRefresh.Stop();
                _checkTurn?.Dispose();
                _checkTurn = null;
            }
            if (_detached) return;
            if (_runs != null)
            {
                foreach (var run in _runs)
                    if (run.Done && run.Source.Search != null) ShowDriveStep(run);
            }
            long now = _filterRefreshClock.ElapsedMilliseconds;
            if (_checkFilterDirty && ShowDeleted.IsChecked == true && OrderedByState &&
                (_checkTask.IsCompleted || now >= _nextFilterRefresh))
            {
                _checkFilterDirty = false;
                RefreshLiveRows();
                long finished = _filterRefreshClock.ElapsedMilliseconds;
                // Leave time for input even when going through all files is expensive.
                _nextFilterRefresh = finished + Math.Max(1000, 9 * (finished - now));
            }
            else UpdateBar();
        }

        readonly ProgressEstimate _checkEstimate = new ProgressEstimate();
        int _estimatedChecks;

        bool _checksToSay, _checksMove;
        WorkPause _stripPause;

        void PlaceCheckProgress()
        {
            bool said = _checksToSay && (_runs?.Length > 1 || ScanFolded);
            CheckCounts.Visibility = said ? Visibility.Visible : Visibility.Collapsed;
            CheckProgress.Visibility = said && _checksMove ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>How far the checks are, in the head of the panel; one drive says it in its own line while that is open.</summary>
        void ShowCheckProgress(bool checking, bool stopped, int checkedFiles, int total)
        {
            bool searching = _runs != null && _runs.Any(run => !run.Done);
            bool show = (_scanStop == null || _scanResultsReady) && _runs != null && (checking || stopped || total > 0 && !searching);
            bool stopping = checking && _checking?.IsCancellationRequested == true;
            bool held = checking && !stopping && _checkPause?.Paused == true;
            // While other drives are being searched, their strip belongs to the search.
            // When checks are the remaining work they take the place of the normal action buttons.
            bool separate = checking && Work.Running;
            if (checking && !separate)
            {
                if (!FileChecks.Running || _stripPause != _checkPause)
                {
                    _stripPause = _checkPause;
                    FileChecks.Begin(Words.Get("Checking files"), StopChecks, _checkPause);
                }
                var latest = _sources.FirstOrDefault(s => !s.CheckTask.IsCompleted && s.LastChecked != -1);
                FileChecks.Report(null, total == 0 ? -1 : checkedFiles / (double)total,
                    string.Format(Words.Get("{0} of {1} files checked"), checkedFiles.ToString("N0"), total.ToString("N0")),
                    latest == null ? null : NameOf(latest, latest.LastChecked));
                if (stopping) FileChecks.Stopping();
            }
            else if (FileChecks.Running)
            {
                FileChecks.End();
                _stripPause = null;
            }
            (_checksToSay, _checksMove) = (show && total > 0, checking && !stopping);
            PlaceCheckProgress();
            double fraction = total > 0 ? checkedFiles / (double)total : 0;
            string done = checkedFiles.ToString("N0"), all = total.ToString("N0");
            CheckCounts.Text = stopping ? Words.Get("Stopping…")
                : !checking && stopped ? Words.Get("Stopped") + ", " + string.Format(Words.Get("{0} of {1} files checked"), done, all)
                : held ? string.Format(Words.Get("File checks paused, {0} of {1} done"), done, all)
                : checking ? string.Format(Words.Get(searching ? "{0} of {1} files checked on ready drives" : "{0} of {1} files checked"), done, all) : Words.Get("All files checked");
            CheckProgress.IsIndeterminate = checkedFiles == 0 && !held;
            CheckProgress.Value = fraction;
            Loading.SetHeld(CheckProgress, held || stopping);
            if (_estimatedChecks != total) _checkEstimate.Reset();
            _estimatedChecks = total;
            string time = _checkEstimate.Update(fraction, held || stopping || !checking);
            if (time.Length != 0) CheckCounts.Text += ", " + time;
        }
    }
}
