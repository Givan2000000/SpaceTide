using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Rename;

namespace Spacetide.UI.Views
{
    // The Rename page: whether the disk still is as the list says. The list is there first; then Windows' record of changes is
    // asked, and the folders it cannot speak for are read behind the list, those in sight and those whose names change first.
    // Renaming waits for none of it: what it changes is looked at again before it starts.
    public partial class RenameView : IRefreshable
    {
        sealed class Checking
        {
            internal readonly CancellationTokenSource Stop = new CancellationTokenSource();
            internal readonly Stopwatch Clock = Stopwatch.StartNew();
            internal int Looked, Of;
        }

        Checking _check;
        Task _lastCheck = Task.FromResult(true);
        /// <summary>The list is being changed in place: no names are worked out from it.</summary>
        bool _planHeld;

        void StopCheck() => _check?.Stop.Cancel();

        bool _checkComes;

        /// <summary>The disk is asked about the list, once what is at work now is over: a new list, or one a stopped check was not done with.</summary>
        void CheckBehind()
        {
            if (_checkComes) return;
            _checkComes = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _checkComes = false;
                if (_check == null) CheckList(again: false);
            }), DispatcherPriority.Background);
        }

        /// <summary>Asks whether the listed folders are as listed, and takes over what is not.</summary>
        /// <param name="again">Folders that were read before are read again too, unless Windows says that nothing happened in them.</param>
        /// <param name="asked">Somebody asked for it: what came into the added folders since is listed too, and they are told what came of it.</param>
        async void CheckList(bool again, bool asked = false)
        {
            StopCheck();
            if (_list.Count == 0 && !(asked && _list.Added.Length > 0) || _running || _done != null || _changing > 0) return;
            var list = _list;
            var check = _check = new Checking();
            var ct = check.Stop.Token;
            var before = _lastCheck;
            var done = new TaskCompletionSource<bool>();
            _lastCheck = done.Task;
            using var loading = asked ? Loading.Begin(this, Words.Get("Refreshing the list"), delayBar: true) : null;
            int gone = 0;
            bool movedBack = false;
            var protect = Protect();
            var arrived = new List<FolderPicks>();
            if (asked) ShowState();
            try
            {
                await before;
                if (ct.IsCancellationRequested) return;
                var seen = Seen();
                var plan = _shown;
                var folders = await Task.Run(() =>
                {
                    if (asked) gone = list.Gone;
                    list.AskChanges(again, ct);
                    return FirstWhatMatters(list.Unsure(), seen, ReferenceEquals(plan?.List, list) ? plan.Order : null);
                }, ct);
                check.Of = folders.Count;
                var found = new List<(int, FolderRead)>();
                var taken = Stopwatch.StartNew();
                for (int at = 0, step = 32; at < folders.Count;)
                {
                    var some = folders.GetRange(at, Math.Min(step, folders.Count - at));
                    var clock = Stopwatch.StartNew();
                    found.AddRange(await Task.Run(() => list.Compare(some, protect.Files, protect.Folders, ct), ct));
                    check.Looked = at += some.Count;
                    step = clock.ElapsedMilliseconds < 120 ? Math.Min(4096, step * 2) : clock.ElapsedMilliseconds > 400 ? Math.Max(8, step / 2) : step;
                    if (found.Count > 0 && (at == folders.Count || taken.ElapsedMilliseconds > 1000))
                    {
                        movedBack |= await TakeOver(list, found, protect, ct);
                        found.Clear();
                        taken.Restart();
                    }
                    loading?.Report((double)at / folders.Count);
                    ShowCheck();
                }
                if (asked && !ct.IsCancellationRequested)
                {
                    var held = Array.ConvertAll(list.Added, folder => HeldScan(folder.Path));
                    int went = 0;
                    await Task.Run(() =>
                    {
                        went = list.Gone - gone;
                        arrived = list.Arrived(held, protect.Files, ct);
                    }, ct);
                    int came = arrived.Sum(folder => folder.Entries.Length);
                    var said = new List<string>();
                    if (came > 0) said.Add(string.Format(Words.Get("{0} added"), came.ToString("N0")));
                    if (went > 0) said.Add(ToolList.Gone(went));
                    _main.Toast(said.Count == 0 ? Words.Get("Checked again. The list is up to date.") : Words.Get("Checked again.") + " " + string.Join(", ", said) + ".", kind: NoteKind.Done);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { App.WriteCrash("rename check", ex); }   // (the list stays as it is: a run looks again at what it changes)
            finally
            {
                bool mine = _check == check;
                if (mine) _check = null;
                done.SetResult(true);
                if (mine) ShowState();
                if (mine && movedBack) ReadAgain();
                // (names that waited for a date have it now)
                else if (mine && _shown?.Pending > 0 && RuleSet.WantsDates(Rules)) Replan();
            }
            if (arrived.Count > 0) Change((now, stop) => ReferenceEquals(now.Added, list.Added) ? now.WithArrived(arrived, protect.Files, protect.Folders, stop) : now);
        }

        // The folders of the rows on screen, then those with names that change, then the others.
        static List<int> FirstWhatMatters(List<int> folders, HashSet<int> seen, int[][] order)
        {
            if (folders.Count < 64) return folders;
            var sorted = new List<int>(folders.Count);
            for (int turn = 0; turn < 3; turn++)
                foreach (int f in folders)
                    if ((seen.Contains(f) ? 0 : order != null && order[f] != null ? 1 : 2) == turn) sorted.Add(f);
            return sorted;
        }

        HashSet<int> Seen()
        {
            var seen = new HashSet<int>();
            _rows?.Each(row => { if (row.Index >= 0 && row.Index < _list.Count) seen.Add(_list.Folder[row.Index]); });
            return seen;
        }

        // In the list itself, so nothing may be working from it: a preview on its way is ended first, and made again after it.
        async Task<bool> TakeOver(RenameList list, List<(int, FolderRead)> found, (Func<string, string> Files, Func<string, string> Folders) protect, CancellationToken ct)
        {
            _planHeld = true;
            _filterEdit?.Cancel();
            try
            {
                await PlanEnded();
                if (ct.IsCancellationRequested || !ReferenceEquals(list, _list)) return false;
                return await Task.Run(() => list.TakeOver(found, protect.Files, protect.Folders, CancellationToken.None));
            }
            finally
            {
                _planHeld = false;
                _shownVersion++;
                // The same rows may now have different names, sizes or dates.
                if (_included != null || _filtering) FilterFiles(changedList: true);
                else Replan();
            }
        }

        async Task PlanEnded()
        {
            _planAgain = false;
            _planStop?.Cancel();
            while (_planning) await Task.Delay(5);
        }

        /// <summary>A quiet word in the head of the list while folders are read behind it.</summary>
        void ShowCheck()
        {
            bool show = _check is { Of: > 0 } check && check.Clock.ElapsedMilliseconds > 500 && check.Looked < check.Of;
            CheckNote.Visibility = show ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            if (show) CheckNote.Text = string.Format(Words.Get("Checking folders, {0} of {1}"), _check.Looked.ToString("N0"), _check.Of.ToString("N0"));
        }

        // ------------------------------------------------------------------ Refresh and F5

        public bool CanRefresh => NoRefresh() == null;
        public string RefreshTip => NoRefresh() ?? Words.Get("Refresh the list") + " (F5)";

        string NoRefresh() => _running ? Words.Get("Wait until the names are changed.") : _changing > 0 ? Words.Get("Wait until the list is ready.")
            : _done != null ? Words.Get("Go back to the list first.") : _list.Count == 0 && _list.Added.Length == 0 ? ToolList.NothingToCheck : null;

        public void Refresh() => CheckList(again: true, asked: true);
    }
}
