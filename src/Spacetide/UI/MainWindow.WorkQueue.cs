using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // Admission and release both happen on the dispatcher. Reserve a place before resuming
        // its worker so two completions in the same dispatcher turn cannot both start the next job.
        readonly List<WorkSlot> _slots = new List<WorkSlot>();
        int _atOnce;   // so many at a time (Settings.TasksAtOnce); 0: as many as do not meet
        bool _oneAtATime => _atOnce == 1;

        // One scan publishes into the live browser. Jobs that change files wait for each other where they meet
        // (WorkPlaces); one that does not say where it works waits for all of them, and they for it.
        internal enum WorkResource { Independent, LiveBrowser, FileChanges }

        internal sealed class WorkSlot : IDisposable, INotifyPropertyChanged
        {
            readonly MainWindow _window;
            internal readonly string Page, Key;
            internal readonly WorkResource Resource;
            internal FrameworkElement Transfer;
            internal Core.WorkPause Pause;      // its own, where a page can have several tasks
            internal bool Waiting = true;
            /// <summary>It did not start at once: what went ahead of it may have changed what it works on.</summary>
            internal bool Waited { get; private set; }
            /// <summary>Its card over its page while it waits; without <see cref="Shows"/>, a notice says that it does.</summary>
            internal BusyCard Card;
            internal bool Shows;
            internal string Said;
            readonly TaskCompletionSource<bool> _ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal Task<bool> Ready => _ready.Task;
            internal CancellationTokenRegistration Cancellation;
            /// <summary>The drives and folders it reads from end to end, from the moment it is asked for: nothing else reads them until it has.</summary>
            internal string[] Reads { get; private set; }
            /// <summary>It ends as soon as somebody asks for a scan.</summary>
            internal bool GivesWay;
            /// <summary>Its scan runs already, also while it waits to be shown: it came from the page or the list of tasks and keeps its drives.</summary>
            internal bool AtWork;
            /// <summary>The drives and folders it works on, of a task that does not keep others from reading them: only a scheduled scan waits.</summary>
            internal string WorksOn;
            internal bool Reading => Reads != null && (!Waiting || AtWork);

            readonly Func<WorkPlaces> _look;
            Task<WorkPlaces> _places;
            readonly Dictionary<WorkSlot, Task<WorkPlaces.Meeting>> _meetings = new Dictionary<WorkSlot, Task<WorkPlaces.Meeting>>();

            internal WorkSlot(MainWindow window, string page, string title, string key, WorkResource resource, Func<WorkPlaces> look)
            { _window = window; Page = page; Title = title; Key = key; Resource = resource; _look = look; }

            internal void SetReads(string target)
            {
                if (target == null && Reads == null) return;
                Reads = target == null ? null : Core.ScanSet.Parts(target);
                _window.ReadersChanged();
            }

            internal void HasRead()
            {
                SetReads(null);
                _window.DispatchQueue();
            }

            /// <summary>The slot after it goes on with what it reads, without a moment in which nobody has it.</summary>
            internal void HandOver() => Reads = null;

            /// <summary>Where it works; null when that is not known.</summary>
            Task<WorkPlaces> Places() => _places ??= _look == null ? Task.FromResult<WorkPlaces>(null) : Task.Run(() =>
            {
                try { return _look(); }
                catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException) { return null; }
            });

            /// <summary>The disks it works on; null when it does not say.</summary>
            internal async Task<string[]> Disks()
            {
                string target = Reads != null ? string.Join(ScanSet.Separator.ToString(), Reads) : WorksOn;
                if (target != null) return await Task.Run(() => BackgroundTasks.DisksOf(target));
                return await Places() is { } places ? await Task.Run(() => places.Drives.SelectMany(BackgroundTasks.DisksOf).Distinct().ToArray()) : null;
            }

            /// <summary>Where it meets a task ahead of it; found out once, and the queue is looked through again when it is.</summary>
            internal Task<WorkPlaces.Meeting> Meets(WorkSlot ahead)
            {
                if (_meetings.TryGetValue(ahead, out var known)) return known;
                async Task<WorkPlaces.Meeting> Find()
                {
                    Task<WorkPlaces> theirs = ahead.Places(), mine = Places();
                    if (theirs.IsCompleted && theirs.Result == null || mine.IsCompleted && mine.Result == null) return new WorkPlaces.Meeting();
                    await Task.WhenAll(theirs, mine);
                    return await Task.Run(() => WorkPlaces.Meet(theirs.Result, mine.Result));
                }
                async void Tell(Task finding)
                {
                    // (mostly a few thousandths of a second: nobody is told that it waits for that)
                    if (await Task.WhenAny(finding, Task.Delay(400)) != finding && Waiting)
                    {
                        Slow = true;
                        _window.DispatchQueue();
                    }
                    try { await finding; } catch (Exception ex) { App.WriteCrash("queue", ex); }
                    if (!_window.IsClosed) _window.DispatchQueue();
                }
                var found = _meetings[ahead] = Find();
                if (!found.IsCompleted) Tell(found);
                return found;
            }

            /// <summary>It is taking its time to find out where the tasks meet.</summary>
            internal bool Slow;

            internal void Admit()
            {
                if (!Waiting) return;
                Waiting = false;
                if (Reads != null) _window.ReadersChanged();
                Card?.Dispose();
                _ready.TrySetResult(true);
            }

            internal void Remove() { if (Waiting) Dispose(); }

            /// <summary>Ahead of its turn.</summary>
            internal void Start()
            {
                if (!Waiting || !Startable) return;
                Admit();
                _window.DispatchQueue();
            }

            internal void Open()
            {
                if (Card != null) Card.Minimized = false;
                if (Transfer != null) _window.SelectTransfer(Transfer);
                else _window.ShowView(Page);
                _window.ShowCurrentCard();
            }

            // What its row in the list of waiting tasks says (WaitingTasks.xaml).
            public string Title { get; }
            /// <summary>What the tasks behind it say they wait for.</summary>
            internal string Name => (Transfer as Views.CopyView)?.JobShort ?? Title;
            public string Place { get; private set; }
            public Geometry Icon => (_window._navMap[TabOf(Page)].Tag as Geometry);
            /// <summary>What it waits for, other than its turn.</summary>
            public string Reason { get; private set; }
            /// <summary>The file, folder or drive that both work on; null when that is not known.</summary>
            internal string Common { get; private set; }
            internal string FullReason => Reason == null || Common == null ? Reason : Reason + ". " + Common;
            /// <summary>The reason in its own row, where the tasks do not all wait for the same.</summary>
            public string OwnReason { get; private set; }
            public string OwnTip => FullReason;
            public bool Startable { get; private set; }
            public string StartTip => Startable ? Words.Get("Run this task now") : FullReason;
            public string RemoveName => string.Format(Words.Get("Remove {0} from queue"), Title);
            public override string ToString() => string.Format(Words.Get("Queued #{0}"), Place) + ", " + Title;
            public event PropertyChangedEventHandler PropertyChanged;

            internal void Wait(int place, string reason, string common, bool startable)
            {
                string at = place.ToString("N0");
                Waited = true;
                if (at == Place && reason == Reason && common == Common && startable == Startable) return;
                (Place, Reason, Common, Startable) = (at, reason, common, startable);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
            }

            internal void SayReason(bool own)
            {
                string said = own ? Reason : null;
                if (said == OwnReason) return;
                OwnReason = said;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OwnReason)));
            }

            public void Dispose()
            {
                if (!_window._slots.Remove(this)) return;
                // The scan may have handed off its reads while this slot still kept a Linux location busy.
                if (Reads == null && WorksOn != null && Wsl.Touches(WorksOn)) _window.ReadersChanged();
                SetReads(null);
                if (Waiting) _window.NoLongerWaits(this);
                Waiting = false;
                Card?.Dispose();
                Cancellation.Dispose();
                foreach (var other in _window._slots) other._meetings.Remove(this);
                _ready.TrySetResult(false);
                BackgroundTasks.WorkEnded();
                _window.DispatchQueue();
            }
        }

        /// <param name="places">Where a job that changes files works: it waits only for the others it meets there.  Asked in the background, so it may not look at the page.</param>
        /// <param name="shows">While it waits, its page says so in the place of its progress.</param>
        /// <param name="reads">The drives and folders it reads from end to end: it waits for whoever reads one of them.</param>
        /// <param name="from">The place in the queue of the scan that goes on in this one.</param>
        internal WorkSlot ScheduleWork(string page, string title, CancellationToken token = default, string operation = null, WorkResource resource = WorkResource.Independent, FrameworkElement transfer = null, Func<WorkPlaces> places = null, bool shows = false, Core.WorkPause pause = null, string reads = null, WorkSlot from = null)
        {
            var slot = new WorkSlot(this, page, title, operation ?? page, resource, places) { Transfer = transfer, Shows = shows, Pause = pause, AtWork = from != null };
            _slots.Add(slot);
            from?.HandOver();
            slot.SetReads(reads);
            if (transfer != null) UpdateTransferBar();
            if (token.IsCancellationRequested || IsClosed || _leaving) { slot.Remove(); from?.Dispose(); return slot; }
            // Even a pane's own Stop button must wake a job waiting for its turn.
            if (token.CanBeCanceled)
                slot.Cancellation = token.Register(() =>
                {
                    if (Dispatcher.CheckAccess()) slot.Remove();
                    else Dispatcher.BeginInvoke(new Action(slot.Remove));
                });
            from?.Dispose();
            DispatchQueue();
            return slot;
        }

        /// <summary>A question about files belongs on the page it was asked for on: whoever went on to another meanwhile is
        /// told, and finds it there.  False when it was stopped instead.</summary>
        /// <param name="transfer">The Copy / Move or Delete list this job belongs to.</param>
        internal async Task<bool> AnswerOn(string page, FrameworkElement transfer = null, CancellationToken stopped = default)
        {
            bool There() => _current == page && (transfer == null || InUse == transfer);
            if (There()) return true;
            string waits = page is "copy" or "rename" ? string.Format(Words.Get("{0} waits for your answer"), Words.Get(page == "copy" ? "Copy / Move" : "Rename")) : Words.Get("The deletion waits for your answer");
            Toast(waits, Words.Get("Show"), () => { if (transfer == null) ShowView(page); else SelectTransfer(transfer); });
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(stopped);
            using (ShowBusy(page, waits, stop.Cancel, holdsResults: false, transfer: transfer))
                while (!There() && !stop.IsCancellationRequested && !IsClosed) await Task.Delay(100);
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            return !stop.IsCancellationRequested && !IsClosed;
        }

        /// <summary>Says that a task waits, and for what: else a click on Delete, Undo or Restore seems to do nothing while files are copied.</summary>
        internal void SayWaits(WorkSlot slot)
        {
            slot.Said = slot.Title + ". " + (slot.FullReason ?? Words.Get("Queued"));
            if (slot.Startable) Toast(slot.Said, Words.Get("Start now"), slot.Start);
            else Toast(slot.Said);
        }

        void NoLongerWaits(WorkSlot slot) { if (slot.Said != null && ToastSaid == slot.Said) ToastClose_Click(this, null); }

        void ShowWaiting(WorkSlot slot)
        {
            if (slot.Card == null)
            {
                BusyCard card = null;
                slot.Card = card = new BusyCard(slot.Page, slot.Title, slot.Remove, Words.Get("Remove from queue"), false, () =>
                {
                    _cards.Remove(card);
                    ShowCurrentCard();
                }) { Transfer = slot.Transfer };
                card.Minimize = () => MinimizeJob(card, true);
                _cards.Add(card);
                ShowCurrentCard();
            }
            slot.Card.Waits(slot.Reason ?? InTurn, slot.Common, slot.Startable ? slot.Start : null);
        }

        void DispatchQueue()
        {
            int running = _slots.Count(s => !s.Waiting || s.AtWork), ahead = 0;
            var waiting = new List<WorkSlot>();
            bool added = false, unread = false;   // (one before it may turn out free to start: with a number at once it goes first)
            WorkSlot next = null;
            foreach (var slot in _slots.ToArray())
            {
                if (!slot.Waiting) continue;
                var (first, meeting, looking) = Ahead(slot);
                if (!IsClosed && first == null && !looking && (_atOnce == 0 || slot.AtWork || running < _atOnce && !unread && (ahead == 0 || !_oneAtATime)))
                {
                    if (slot.Place != null)
                    {
                        next = slot;
                        NoLongerWaits(slot);
                    }
                    if (!slot.AtWork) running++;
                    slot.Admit();
                }
                else
                {
                    ahead++;
                    if (looking && first == null && !slot.Slow)
                    {
                        unread = true;
                        continue;
                    }
                    bool isNew = slot.Place == null;
                    added |= isNew;
                    waiting.Add(slot);
                    string reason = slot.Resource == WorkResource.LiveBrowser ? first == null ? null : Words.Get("Waiting for the current scan to finish") :
                        first != null ? string.Format(Words.Get(IsPaused(first) ? "Waits for: {0} (paused)" : "Waits for: {0}"), first.Name) :
                        looking ? Words.Get("Waiting for the current file changes to finish") : null;
                    slot.Wait(waiting.Count, reason, meeting?.At == null ? null : string.Format(Words.Get("Both work on {0}"), meeting.At),
                        !looking && (first == null || meeting?.DriveOnly == true || first.Waiting && Ahead(slot, queued: false) is var now && (now.First == null || now.Meeting?.DriveOnly == true)));
                    if (slot.Shows) ShowWaiting(slot);
                    else if (isNew && slot.Resource == WorkResource.FileChanges) SayWaits(slot);
                }
            }
            WaitingRows.Show(waiting, _atOnce > 0 ? InTurn : "");
            RefreshActivityCounts();
            if (added) TaskAdded();
            if (next != null && AfterStop) TellNext(next);
        }

        // since a stopped task was gone from the list: its turn ends with it, or a moment later
        readonly Stopwatch _sinceStop = new Stopwatch();
        bool ScanStopping => _scanPage != null && !StopScan.IsEnabled;
        bool AfterStop => ScanStopping || _sinceStop.IsRunning && _sinceStop.ElapsedMilliseconds < 1000 ||
            ToolActivities.Children.OfType<Controls.ToolActivity>().Any(row => row.Stopping);

        /// <summary>A task was stopped and the one behind it starts: said, or it looks as if the stopped one went on.</summary>
        async void TellNext(WorkSlot slot)
        {
            await Task.Delay(400);   // (the stopped one first says how it ended)
            if (IsClosed || _leaving || !_slots.Contains(slot)) return;
            ToolActivities.Children.OfType<Controls.ToolActivity>().LastOrDefault(row => row.Page == slot.Page)?.Light();
            bool said = ToastHost.Visibility == Visibility.Visible;
            if (said && _toastAct != null) return;   // (what it offers stays in reach)
            string text = string.Format(Words.Get("Next task started: {0}."), slot.Title);
            if (said) text = ToastSaid + "\n" + text;
            if (_current == slot.Page && (slot.Transfer == null || slot.Transfer == InUse)) Toast(text);
            else Toast(text, Words.Get("Show"), slot.Open);
        }

        void OrderQueue(IEnumerable<WorkSlot> waiting)
        {
            var order = waiting.Where(slot => slot.Waiting && _slots.Contains(slot)).ToArray();
            _slots.RemoveAll(order.Contains);
            _slots.AddRange(order);
            DispatchQueue();
        }

        /// <summary>
        /// What keeps a task from starting: the first it meets of those at work and, if they change files, of those ahead of it in
        /// the queue, for nobody renames a folder that the task before was to delete.  What only shares a drive with it holds it
        /// back while it is at work, not while it is paused.  Two transfers that share no file have always gone side by side
        /// (<see cref="BeginTransfer"/> looks at that).
        /// </summary>
        (WorkSlot First, WorkPlaces.Meeting Meeting, bool Looking) Ahead(WorkSlot slot, bool queued = true)
        {
            WorkSlot first = null;
            WorkPlaces.Meeting where = null;
            bool looking = false, behind = false, files = slot.Resource == WorkResource.FileChanges;
            if (slot.Resource != WorkResource.LiveBrowser && Reader(slot) is { } reader) return (reader, null, false);
            if (slot.Resource == WorkResource.Independent) return default;
            foreach (var other in _slots)
            {
                if (other == slot) behind = true;
                if (other == slot || other.Resource != slot.Resource || other.Waiting && (behind || !files || !queued)) continue;
                if (!files) return (other, null, false);
                if (slot.Transfer is Views.CopyView { DirectTransfer: true } && other.Transfer is Views.CopyView { DirectTransfer: true }) continue;
                var found = slot.Meets(other);
                if (!found.IsCompleted) looking = true;
                else if (found.Status == TaskStatus.RanToCompletion && found.Result == null || first != null && !where.DriveOnly) continue;
                else
                {
                    var at = found.Status == TaskStatus.RanToCompletion ? found.Result : new WorkPlaces.Meeting();
                    if (at.DriveOnly && (first != null || other.Waiting || IsPaused(other))) continue;
                    (first, where) = (other, at);
                }
            }
            if (first == null && !looking && slot.Resource == WorkResource.LiveBrowser) first = Reader(slot);
            return (first, where, looking);
        }

        bool IsPaused(WorkSlot slot) => slot.Pause != null ? slot.Pause.Paused : slot.Transfer != null ? _cards.Any(card => card.Transfer == slot.Transfer && card.Pause?.Paused == true)
            : ToolActivities.Children.OfType<ToolActivity>().Any(row => row.Page == slot.Page && row.Paused);

        /// <summary>Why a task waits that nothing else holds back.</summary>
        string InTurn => Words.Get(_oneAtATime ? "They start one at a time, in this order." : "They start in this order.");

        internal void ApplyWorkMode() => SetWorkMode(Settings.Current.TasksAtOnce);

        void SetWorkMode(int atOnce)
        {
            _atOnce = atOnce;
            WorkMode.Content = string.Format(Words.Get("At once: {0}"), Settings.TasksChoices.Single(choice => choice.Value == atOnce).Label);
            // (nothing can run or wait yet while the window is made: that is said once it is there)
            if (IsLoaded) DispatchQueue();
            else Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(DispatchQueue));
        }

        ContextMenu WorkMenu()
        {
            var built = new ContextMenu();
            var menu = new PageMenu(built.Items);
            foreach (var (label, atOnce) in Settings.TasksChoices)
                menu.Choice(label, _atOnce == atOnce, () =>
                {
                    Settings.Current.TasksAtOnce = atOnce;
                    Settings.Current.Save();
                    ApplyWorkMode();
                    if (ViewHost.Content is Views.SettingsView settings) settings.Refresh();
                });
            menu.Line();
            menu.Add(Words.Get("Task animation…"), () => TaskAnimation_Click(this, null), tip: Words.Get("Preview and choose an animation for running tasks."));
            return built;
        }
    }
}
