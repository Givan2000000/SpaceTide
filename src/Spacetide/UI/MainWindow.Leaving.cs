using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The main window: ending the program while tasks still run or wait.
    public partial class MainWindow
    {
        bool _leaving;   // its tasks are being stopped, then it ends
        bool _asksToLeave;   // the question about them is open

        // Work that only fills a page, or looks for changes by itself, is lost to nobody: the program ends without a question.
        static readonly string[] OnlyReads = { "clean", "build-folders", "health", "saved-check", "background-check" };
        bool Matters(ToolActivity row) => !_loads.ContainsValue(row) && Array.IndexOf(OnlyReads, row.Key) < 0;

        bool _asksOnClose;   // (screenshot and timing modes close without a question)
        bool _closeWaits;    // the question before closing is about to come up

        /// <summary>Closing waits for an answer: there are tasks, or they are being asked about or stopped.</summary>
        bool HoldsForTasks => !BackgroundTasks.KeepsRunning && !Settings.Disabled && !BackgroundTasks.Exiting &&
            (_leaving || _asksToLeave || Tasks.Any() || _slots.Any(slot => slot.Waiting) || ScanToLeave != null || Refreshes);

        /// <summary>The first close asks: close, or wait in the notification area?  The answer is kept (Settings changes it).</summary>
        static bool AsksAboutTray => !Settings.Disabled && !BackgroundTasks.Exiting && App.OneMore == null && !Settings.Current.TrayAsked && !Settings.Current.TrayMode;

        /// <summary>
        /// Asks once the closing is over, not in the middle of it: a window that is closing cannot be closed by anyone else, so
        /// Windows signing out, or Setup replacing the program, ended in an error while the question was open.
        /// </summary>
        void AskThenClose()
        {
            if (_closeWaits) return;
            _closeWaits = true;
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    if (IsClosed || BackgroundTasks.Exiting) return;
                    if (HoldsForTasks ? StaysForTasks() : AsksAboutTray && !AnsweredAboutTray()) return;
                    if (AskAboutLinux) await AskLinuxOnExit();
                }
                finally { _closeWaits = false; }
                if (!IsClosed && !BackgroundTasks.Exiting) Close();
            }));
        }

        bool _askedAboutLinux;
        bool AskAboutLinux => !_askedAboutLinux && !BackgroundTasks.KeepsRunning && !BackgroundTasks.Exiting &&
            WslSessions.Current?.StartedHere().Length > 0;

        internal async Task AskLinuxOnExit()
        {
            if (_askedAboutLinux || WslSessions.Current == null) return;
            _askedAboutLinux = true;
            foreach (string name in WslSessions.Current.StartedHere())
                if (WslSessions.Current.InUse(name)) await StopLinux(name, onExit: true);
        }

        internal async Task<bool> StopLinux(string name, bool onExit)
        {
            var sessions = WslSessions.Current;
            if (sessions == null) return false;
            string title = string.Format(Words.Get(onExit ? "SpaceTide started {0}. Stop it before exiting?" : "Stop {0}?"), name);
            string warning = string.Format(Words.Get("This ends every program running in {0}, including programs outside SpaceTide. Save your work first. Unsaved changes may be lost."), name);
            if (!Dialogs.Confirm(IsVisible ? this : null, title, warning, Words.Get("Stop distro"), danger: true, review: true,
                cancelText: onExit ? "Exit without stopping" : "Cancel")) return false;
            if (!onExit && ReadingLinux(Wsl.BridgeRoot + name)) return false;
            if (await sessions.Stop(name, onExit)) return true;
            if (!IsClosed) Dialogs.Info(IsVisible ? this : null, Words.Get("Stop distro"), string.Format(Words.Get("Could not stop {0}. Check its status in WSL."), name));
            return false;
        }

        /// <summary>False: Cancel or Esc, the window stays.</summary>
        bool AnsweredAboutTray()
        {
            int choice = Dialogs.Choose(this, Words.Get("Keep SpaceTide running in the system tray?"),
                Words.Get("Keep scans and other work running when you close the window. Click the icon by the clock to return.") +
                Environment.NewLine + Environment.NewLine + Words.Get("You can change this later in Settings."),
                new[] { Words.Get("Keep in tray"), Words.Get("Exit SpaceTide"), Words.Get("Cancel") }, -1, 0);
            if (choice < 0) return false;
            Settings.Current.TrayAsked = true;
            Settings.Current.TrayMode = choice == 0;
            Settings.Current.Save();
            BackgroundTasks.Apply();
            return true;
        }

        /// <summary>The scan in view.  One that is being stopped still counts: it keeps the drives that are done.</summary>
        RunningScan ScanToLeave => _shownScan is RunningScan scan && (!scan.Stop.IsCancellationRequested || scan.Progress.KeepFinished) ? scan : null;

        /// <summary>Asks what becomes of the tasks.  Says whether the program stays for them: for good, or until they have stopped.</summary>
        internal bool StaysForTasks()
        {
            if (Settings.Disabled || BackgroundTasks.Exiting) return false;
            if (_leaving) return true;
            if (_asksToLeave) { AnswerFirst(); return true; }
            var tasks = LeavingTasks();
            if (tasks.Count == 0) return false;
            if (!IsVisible) _ = ShowFromTray();
            _asksToLeave = true;
            int answer;
            bool resume;
            try { answer = AskLeaving(tasks, out resume); }
            finally { _asksToLeave = false; }
            if (answer == 0)
            {
                if (resume)
                {
                    foreach (var row in ToolActivities.Children.OfType<ToolActivity>().Where(row => row.Paused)) row.PauseToggle.IsChecked = false;
                    if (_shownScan != null || Refreshes) PauseScan.IsChecked = false;
                }
                BackgroundTasks.StayOnce();
                HideToTray();
            }
            else if (answer == 1) StopAndExit();
            return true;
        }

        /// <summary>Closing was asked for from outside (the taskbar, another program) while a question is open: that one comes to the front.</summary>
        void AnswerFirst()
        {
            var question = OwnedWindows.Cast<Window>().LastOrDefault(window => window.IsVisible);
            if (ShowActivated) question?.Activate();
        }

        internal IEnumerable<ToolActivity> Tasks => ToolActivities.Children.OfType<ToolActivity>().Where(Matters);

        List<LeavingTask> LeavingTasks()
        {
            var tasks = Tasks.Select(row => new LeavingTask(row))
                .Concat(_slots.Where(slot => slot.Waiting).Select(slot => new LeavingTask(slot.Title, slot.Reason))).ToList();
            // (what the card in view shows has no row among the tasks)
            if (ScanToLeave is RunningScan scan)
                tasks.Insert(0, new LeavingTask(string.Format(Words.Get("Scan {0}"), Words.Label(scan.Progress.Live.Target)), scan.Progress, _scanTimer, scan.Stop.Token));
            else if (Refreshes)
                tasks.Insert(0, new LeavingTask(string.Format(Words.Get("Refresh {0}"), Words.Label(_quietTree.Target)), _progress, _scanTimer, _quietCts.Token));
            return tasks;
        }

        /// <summary>The drives are read again because the person asked for it. (A look into Windows' record of changes takes a moment and is asked for again as quickly.)</summary>
        bool Refreshes => _quietUpdate && _quietAsked && _quietTree != null && _quietCts != null && _checkCancel != null && _progress != null;

        /// <summary>The question itself: which of its answers it was.</summary>
        /// <param name="resumes">What is paused is to go on.</param>
        int AskLeaving(List<LeavingTask> tasks, out bool resumes)
        {
            bool paused = tasks.Any(task => task.Paused), timed = tasks.Any(task => !string.IsNullOrEmpty(task.Left));
            var table = new SmallTable<LeavingTask>(Words.Get("Tasks"), tasks) { ItemContainerStyle = V.StyleOf("BarRow"), MaxHeight = 28 * 8.5, MinWidth = 680, SelectionMode = SelectionMode.Single }
                .Column(Words.Get("Task"), 180, nameof(LeavingTask.Title), all => all.OrderBy(task => task.Title, StringComparer.CurrentCulture))
                .Column(Words.Get("Done"), 66, nameof(LeavingTask.Percent), all => all.OrderBy(task => task.BarShare), number: true)
                .Column(Words.Get("Now"), timed ? 280 : 410, nameof(LeavingTask.Now), all => all.OrderBy(task => task.Now, StringComparer.CurrentCulture));
            if (timed) table.Column(Words.Get("Time left"), 130, nameof(LeavingTask.Left), all => all.OrderBy(task => task.Left, StringComparer.CurrentCulture));
            table.SortedBy(nameof(LeavingTask.Percent), descending: true);
            // (a paused one finishes only when it goes on: chosen here, for nobody sees it in the tray)
            var resume = new CheckBox { Content = Words.Get("Resume what is paused"), IsChecked = true, Margin = V.Space(20, 10, 20, 0), HorizontalAlignment = HorizontalAlignment.Left };
            // (one more window has no icon by the clock to wait behind)
            bool more = App.OneMore != null;
            string stop = tasks.Count == 1 ? Words.Get("Stop and exit") : Words.Get("Stop all and exit"),
                ends = tasks.Count == 1 ? Words.Get("Stop and exit ends it now. What is done so far is kept.") : Words.Get("Stop all and exit ends them now. What is done so far is kept.");
            int answer = Dialogs.Choose(this, tasks.Count == 1 ? Words.Get("A task is not finished yet") : string.Format(Words.Get("{0} tasks are not finished yet"), tasks.Count.ToString("N0")),
                more ? ends : tasks.Count == 1 ? Words.Get("Keep in tray closes the window and lets it finish. The icon by the clock opens the window again.")
                    : Words.Get("Keep in tray closes the window and lets them finish. The icon by the clock opens it again."),
                more ? new[] { stop, Words.Get("Cancel") } : new[] { Words.Get("Keep in tray"), stop, Words.Get("Cancel") }, primaryIndex: more ? 1 : 0,
                table: paused && !more ? new StackPanel { Children = { table, resume } } : table, warning: more ? null : ends);
            if (more && answer == 0) answer = 1;
            foreach (var task in tasks) task.Leave();
            resumes = paused && !more && resume.IsChecked == true;
            return answer;
        }

        async void StopAndExit()
        {
            try { await StopTasks(); }
            finally { BackgroundTasks.Exit(); }   // (it was asked to end: it does, whatever a task says to that)
        }

        async Task StopTasks()
        {
            _leaving = ScanHistory.Closing = true;
            foreach (var slot in _slots.Where(slot => slot.Waiting).ToList()) slot.Remove();
            foreach (var row in ToolActivities.Children.OfType<ToolActivity>().ToList()) row.RequestStop();
            bool refreshed = Refreshes;
            if (_shownScan != null || refreshed) StopShownScan(keep: true);
            // (each ends at a safe place: a file half written is taken away first)
            for (int i = 0; i < 100 && (Tasks.Any() || _shownScan != null || refreshed && !_quietFinished.IsCompleted); i++)
            {
                await Task.Delay(100);
                // it takes a moment: what is still stopping is there to see
                if (i == 5 && !_tasksOpen)
                {
                    _tasksOpen = true;
                    ShowTasks();
                }
            }
        }
    }

    /// <summary>A task in the question whether to end the program; its row follows the task.</summary>
    sealed class LeavingTask : INotifyPropertyChanged
    {
        readonly ToolActivity _row;

        internal LeavingTask(ToolActivity row) : this(row.Title)
        {
            _row = row;
            _row.Changed += Follow;
        }

        readonly ScanProgress _scan;
        readonly DispatcherTimer _timer;

        readonly CancellationToken _stopping;

        /// <summary>The scan or refresh in view, as often as the window itself shows how far it is.</summary>
        internal LeavingTask(string title, ScanProgress scan, DispatcherTimer timer, CancellationToken stopping) : this(title)
        {
            (_scan, _timer, _stopping) = (scan, timer, stopping);
            _timer.Tick += Follow;
        }

        readonly string _waits;

        internal LeavingTask(string title, string waits = null) => (Title, _waits) = (title, waits ?? Words.Get("Queued"));

        public string Title { get; }
        public string Percent => _scan == null ? _row?.Percent : _scan.Fraction < 0 ? "" : Format.Done(BarShare);
        internal bool Paused => _row?.Paused == true || _scan?.Pause?.Paused == true && !_stopping.IsCancellationRequested;
        string At => _row?.Now ?? (_scan == null ? null : ToolList.Count(Interlocked.Read(ref _scan.Files), "file", "files"));
        public string Now => _stopping.IsCancellationRequested ? Words.Get("Stopping…") : At == null ? _waits : Paused ? Words.Get("Paused") + (At.Length > 0 ? ", " + At : "") : At;
        public string Left => _row?.Left;
        public double BarShare => _row?.Fraction ?? Math.Max(0, Math.Min(1, _scan?.Fraction ?? 0));
        public double BarWithin => 0;
        public Brush BarInk => V.Res("AccentSoft");

        public event PropertyChangedEventHandler PropertyChanged;
        void Follow() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        void Follow(object sender, EventArgs e) => Follow();

        internal void Leave()
        {
            if (_row != null) _row.Changed -= Follow;
            if (_timer != null) _timer.Tick -= Follow;
        }
    }
}
