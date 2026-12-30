using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        readonly List<BusyCard> _cards = new List<BusyCard>();
        readonly Dictionary<Loading, ToolActivity> _loads = new Dictionary<Loading, ToolActivity>();
        readonly Dictionary<Loading, string> _shortLoads = new Dictionary<Loading, string>();
        DispatcherTimer _loadDelay;
        string _scanPage;
        /// <summary>The tasks lie over the page until one goes to another or, docked, under every page.  They never open by themselves:
        /// the status line names what runs, with its own Pause and Stop.</summary>
        bool _tasksOpen = Settings.Current.KeepTasksOpen, _tasksUp;   // (up: on screen, or on its way there)
        DispatcherTimer _tasksLit, _taskClock;
        bool _tasksFit;   // more came than there is room for, or nothing is left, and the pointer is in the way
        /// <summary>The task the status line names; none while it names the scan, or nothing.</summary>
        ToolActivity _peek;

        internal string CurrentPage => _current;
        internal void ApplyTaskAnimation()
        {
            var s = Settings.Current;
            Application.Current.Resources["TaskAnimationChoice"] = s.Animation;
            Application.Current.Resources["ProgressMotionChoice"] = s.ProgressStyle != BarMotion.Automatic ? s.ProgressStyle :
                s.Animation == TaskAnimation.Still ? BarMotion.Still : BarMotion.Sweep;
            BackgroundTasks.ShowSign();
        }

        void TaskAnimation_Click(object sender, RoutedEventArgs e)
        {
            ShowView("settings");
            GetView<Views.SettingsView>("settings").ShowTaskAnimation();
        }

        bool HoldingResults => _cards.Any(card => card.HoldsResults);
        internal bool HasActiveWork => IsBusy || ToolActivities.Children.Count > 0 || _slots.Count > 0 || _shortLoads.Count > 0;
        /// <summary>Something runs that the person or the schedule began: not a page that reads what it shows whenever it is opened, which
        /// can take minutes on a drive that does not answer.</summary>
        internal bool Works => IsBusy || Tasks.Any() || _slots.Any(slot => Array.IndexOf(OnlyReads, slot.Key) < 0);

        /// <summary>The scan in view is of other places: a check of the results that were there before has no need to wait for it.</summary>
        internal bool ScansElsewhere(string target) => AppState.I.IsScanning && !_refreshing && !HoldingResults && !ScanSet.Overlaps(_scanPath, target);

        /// <summary>What a scheduled scan has to wait for: a task that works on one of its disks, or does not say where it works ("" when it has
        /// no name either).  What works elsewhere is no reason to: then null.</summary>
        internal async Task<string> HoldsBack(string target, string[] disks)
        {
            // (the scan on screen is not replaced under a refresh or a deletion)
            if (IsBusy && !ScansElsewhere(target) && (AppState.I.Tree is { } shown && ScanSet.Overlaps(shown.Target, target) || !_slots.Any(slot => !slot.Waiting && slot.Resource != WorkResource.Independent))) return AppState.I.IsScanning ? string.Format(Words.Get("Scan {0}"), Words.Label(_scanPath)) : "";
            var slots = _slots.Where(slot => !slot.GivesWay && Array.IndexOf(OnlyReads, slot.Key) < 0).ToArray();
            if (Tasks.FirstOrDefault(row => !slots.Any(slot => slot.Page == row.Page && (slot.Key == row.Key || slot.Transfer != null))) is { } other) return other.Title;
            foreach (var slot in slots)
            {
                var theirs = await slot.Disks();
                if (_slots.Contains(slot) && (theirs == null || theirs.Intersect(disks).Any())) return slot.Title;
            }
            return null;
        }

        void PageLoadChanged(string page, Loading load, bool started)
        {
            if (IsClosed) return;
            RestLater();
            if (started)
            {
                // Typing a query can start and finish a preview between two paints. Give it its
                // in-page bar immediately and reserve a footer row only for longer reads.
                _shortLoads.Add(load, page);
                if (_loadDelay == null)
                {
                    _loadDelay = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(240) };
                    _loadDelay.Tick += (s, e) =>
                    {
                        _loadDelay.Stop();
                        foreach (var pending in _shortLoads)
                        {
                            var row = AddActivity(pending.Value);
                            row.Update(pending.Key.Activity, null, false);
                            _loads.Add(pending.Key, row);
                        }
                        _shortLoads.Clear();
                        RefreshActivityCounts();
                    };
                }
                if (!_loadDelay.IsEnabled) _loadDelay.Start();
            }
            else if (_shortLoads.Remove(load))
            {
                if (_shortLoads.Count == 0) _loadDelay.Stop();
            }
            else if (_loads.TryGetValue(load, out var row))
            {
                _loads.Remove(load);
                RemoveActivity(row);
            }
        }

        /// <summary>The pages are let go of: what only fills them stops, and has no row any more, as nobody hears of its end.</summary>
        void ForgetLoads()
        {
            _shortLoads.Clear();
            foreach (var row in ToolActivities.Children.OfType<ToolActivity>().Where(row => row.Page != "home" || _loads.ContainsValue(row)).ToList())
            {
                if (!_loads.ContainsValue(row)) row.RequestStop();
                RemoveActivity(row);
            }
            _loads.Clear();
        }

        /// <summary>A task's card over its page, and its row in the footer.  A task that can be stopped has a Pause beside
        /// Stop: <paramref name="pause"/>, which its workers wait at between files, or, for one that cannot pause,
        /// <paramref name="noPause"/>: why not, on the greyed button.  A task that can be stopped can be minimized
        /// into the footer (<paramref name="minimize"/> false keeps it over its page); <paramref name="about"/> says
        /// in a sentence what it does, on the card only: the card is the long view of the task, its row the short one.
        /// With a <paramref name="place"/> the card stands in that part of the page and leaves the rest of it free.
        /// Work that only prepares what its page is there for (<paramref name="prepares"/>) goes by <paramref name="text"/>
        /// everywhere: nobody is to think that files are being deleted while they are only listed.  Its row is called
        /// <paramref name="row"/> instead, and one that starts <paramref name="minimized"/> leaves its page free from the start.</summary>
        internal BusyCard ShowBusy(string page, string text, Action cancel = null, string cancelLabel = null, bool holdsResults = true,
            WorkPause pause = null, string noPause = null, FrameworkElement transfer = null, bool minimize = true, string about = null, ContentControl place = null, bool prepares = false, string row = null, bool minimized = false)
        {
            BusyCard card = null;
            var line = AddActivity(page, transfer: transfer, open: () => OpenCard(card), title: row ?? (prepares ? text : null));
            card = new BusyCard(page, text, cancel, cancelLabel ?? Words.Get("Stop"), holdsResults, () =>
            {
                _cards.Remove(card);
                if (place?.Content == card) place.Content = null;
                RemoveActivity(line);
                ShowCurrentCard();
            }, pause, noPause, minimize && place == null, about) { Transfer = transfer, Row = line, Place = place, Minimized = minimized };
            if (place != null) place.Content = card;
            card.Minimize = () => MinimizeJob(card, !prepares && holdsResults == false);
            void Report()
            {
                var (done, now) = card.Detail;
                line.Update(card.BusyText.Text, card.Stop, card.Stopping, card.BusyProgress.IsIndeterminate ? -1 : card.BusyProgress.Value,
                    pause: card.Pause, noPause: card.NoPause, done: done, now: now, speed: card.BusySpeed.Text, time: card.BusyTime.Text);
                if (card.HasBar) line.MirrorBar(card.BusyParts, card.BarText);
            }
            card.Changed += Report;
            Report();
            _cards.Add(card);
            ShowCurrentCard();
            RefreshActivityCounts();
            if (minimized) TaskAdded();
            return card;
        }

        /// <summary>Shows at the foot of the list that files are copied or moved into that it has begun, and how far it is.  Null where there is no such list on screen.</summary>
        internal Arrival Arriving(string folder, BusyCard card, string title)
        {
            var at = ViewHost.Content is CommanderView files ? files.Receiving(folder).Arrivals : (ViewHost.Content as ExploreView)?.Arrivals;
            if (at?.IsVisible == true) return new Arrival(at, card, title);
            if (IsVisible) Toast(title);
            return null;
        }

        /// <summary>A click on a task's row in the footer: its page, with its card over it again.</summary>
        void OpenCard(BusyCard card)
        {
            if (card == null || IsClosed) return;
            // (the one that was up goes back to its row)
            foreach (var other in _cards) if (other != card && other.CanMinimize && other.Page == card.Page && other.Transfer == card.Transfer) other.Minimized = true;
            card.Minimized = false;
            if (card.Transfer != null) SelectTransfer(card.Transfer);
            else ShowView(card.Page);
            ShowCurrentCard();
        }

        void ShowCurrentCard()
        {
            if (_undoPage != InUse) EndUndo();   // (its page was left)
            var card = _cards.LastOrDefault(c => !c.Minimized && c.Place == null && c.Page == _current && (c.Transfer == null || c.Transfer == InUse));
            UpdateTransferBar();
            BusyOverlay.Content = card;
            BusyOverlay.Visibility = card == null ? Visibility.Collapsed : Visibility.Visible;
            // The originating pane stays protected even when the keyboard previously had focus in it.
            HostInUse.IsEnabled = card == null;
            PageLocation.IsEnabled = card == null;
            NavTools.IsEnabled = card == null;
            if (card == null) KeysBack();
            ShowPeek();
        }

        ToolActivity AddActivity(string page, string key = null, FrameworkElement transfer = null, Action open = null, string title = null)
        {
            var row = new ToolActivity(key, page, title ?? JobName(transfer) ?? NameOf(page), open ?? (() =>
            {
                if (transfer != null) SelectTransfer(transfer);
                else ShowView(page);
            }), own: title != null);
            row.PauseStateChanged += DispatchQueue;   // (what only waits for it to leave the drive free goes on; the counts are taken there too)
            ToolActivities.Children.Add(row);
            return row;
        }

        internal ToolActivity StartActivity(string page, string title, Action stop, WorkPause pause = null, string noPause = null)
        {
            var row = AddActivity(page);
            row.Update(title, () =>
            {
                row.SetStopping(true);
                stop();
            }, false, pause: pause, noPause: noPause);
            RefreshActivityCounts();
            TaskAdded();
            return row;
        }

        internal void RemoveActivity(ToolActivity row)
        {
            row.PauseStateChanged -= DispatchQueue;
            row.DetachPause();
            if (row.Stopping) _sinceStop.Restart();
            ToolActivities.Children.Remove(row);
            RefreshActivityCounts();
        }

        internal void ShowToolActivity(FrameworkElement owner, string page, string text, Action stop = null,
            bool stopping = false, string operation = null, double fraction = -1, int? recoveryDrives = null, string stopLabel = null,
            WorkPause pause = null, string noPause = null, string done = null, string now = null, string time = null)
        {
            if (IsClosed || !_views.TryGetValue(page, out var view) || view != owner) return;
            string key = operation ?? page;
            var row = ToolActivities.Children.OfType<ToolActivity>().FirstOrDefault(a => a.Page == page && a.Key == key);
            if (text == null)
            {
                if (row != null) RemoveActivity(row);
                return;
            }
            if (_slots.Any(slot => slot.Waiting && slot.Page == page && slot.Key == key)) return;
            bool added = row == null, counts = added || row.RecoveryDrives != recoveryDrives;
            row ??= AddActivity(page, key);
            row.RecoveryDrives = recoveryDrives;
            row.Update(text, stop, stopping, fraction, stopLabel, pause, noPause, done, now, time: time);
            if (counts) RefreshActivityCounts();
            if (added) TaskAdded();
        }

        void TrackScan(string page)
        {
            bool added = page != null && _scanPage == null;
            if (page == null && ScanStopping) _sinceStop.Restart();
            _scanPage = page;
            RefreshActivityCounts();
            if (added) TaskAdded();
        }

        void RefreshActivityCounts()
        {
            if (IsClosed) return;
            BackgroundTasks.ShowWorking();
            int running = 0, paused = 0, waiting = 0, recovery = 0, drives = 0;
            bool scanPaused = _progress?.Pause?.Paused == true;
            foreach (var entry in _navMap)
            {
                bool ownsScan = entry.Key == TabOf(_scanPage);
                int active = ownsScan && !scanPaused ? 1 : 0, held = ownsScan && scanPaused ? 1 : 0,
                    queued = _slots.Count(slot => slot.Waiting && TabOf(slot.Page) == entry.Key);
                foreach (ToolActivity row in ToolActivities.Children)
                {
                    if (TabOf(row.Page) != entry.Key) continue;
                    if (row.Paused) held++;
                    else
                    {
                        active++;
                        if (row.RecoveryDrives is int n) { recovery++; drives += n; }
                    }
                }
                running += active;
                paused += held;
                waiting += queued;
                int count = active + held + queued;
                var nav = entry.Value;
                string status = Counts(active, held, queued);
                if (AutomationProperties.GetItemStatus(nav) == status) continue;
                AutomationProperties.SetItemStatus(nav, status);
                nav.SetValue(Loading.PendingProperty, count);
                nav.SetValue(Loading.ActivityProperty, active > 0 ? (held > 0 ? "Mixed" : "Running")
                    : held > 0 ? "Paused" : queued > 0 ? "Queued" : "");
                ListPage(entry.Key);
                Tabs.InvalidateMeasure();   // (the menu there tells of the tools in it)
            }
            string summary;
            if (recovery > 0)
            {
                // "1 recovery task", "{0} recovery tasks on 1 active drive", "{0} recovery tasks across {1} active drives" and so on
                summary = string.Format(Words.Get((recovery == 1 ? "1 recovery task" : "{0} recovery tasks") +
                    (drives == 0 ? "" : drives == 1 ? " on 1 active drive" : " across {1} active drives")), recovery, drives);
                if (running > recovery) summary += ", " + string.Format(Words.Get("{0} other running"), running - recovery);
                if (paused > 0) summary += ", " + string.Format(Words.Get("{0} paused"), paused);
                if (waiting > 0) summary += ", " + string.Format(Words.Get("{0} queued"), waiting);
            }
            else summary = Counts(running, paused, waiting);
            TaskSummary = summary;
            ActivityTotal.Text = Counts(running, paused, waiting);
            ActivityCount.Text = (running + paused + waiting).ToString("N0");
            ActivityTotal.Visibility = summary.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            NoTasks.Visibility = summary.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
            ShowTasks();
        }

        /// <summary>What runs, in full: the status line has room for the numbers only.</summary>
        internal string TaskSummary { get; private set; } = "";

        /// <summary>The tasks where they belong now, and the status line's own word on what runs.</summary>
        void ShowTasks()
        {
            bool page = _chartRoom == ChartRoom.Page, open = page && _tasksOpen, over = !Settings.Current.KeepTasksOpen, was = _tasksUp;
            _tasksUp = open;
            Grid.SetRow(TasksRoom, over ? 2 : 4);   // (4: a row of its own between the page and the status line)
            TasksRoom.LayoutUpdated -= AboveStrip;
            if (open && over) TasksRoom.LayoutUpdated += AboveStrip;
            AboveStrip(null, null);
            TasksPane.Shade = over ? 14 : 0;
            bool fresh = TasksPane.Visibility != Visibility.Visible;
            if (open) TasksPane.Visibility = Visibility.Visible;
            else if (was && over && page) Glide(TasksPane, false, gone: TasksGone);
            else if (!was || !over || !page) TasksGone();
            ButtonMenu.SetIsOpen(ActivityButton, open);
            KeepTasks.IsChecked = Settings.Current.KeepTasksOpen;
            if (!open) _tasksFit = false;
            else if (double.IsNaN(TaskLists.Height)) OpenTasks();
            else FitTasks();
            if (open && !was)
            {
                _tasksLit?.Stop();
                ActivityButton.ClearValue(BackgroundProperty);   // (it shows that they are open now, not that one was added)
                if (over) Glide(TasksPane, true, fresh);
            }
            if (open && (ToolActivities.Children.Count > 0 || _tasksFit))
            {
                if (_taskClock == null)
                {
                    _taskClock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    _taskClock.Tick += (s, e) =>
                    {
                        ShowSpent();
                        if (_tasksFit) FitTasks();
                    };
                }
                if (!_taskClock.IsEnabled) ShowSpent();
                _taskClock.Start();
            }
            else _taskClock?.Stop();
            var pauses = Pauses();
            PauseAll.Visibility = pauses.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            PauseAll.Content = Words.Get(pauses.Any(p => p.IsChecked != true) ? "Pause all" : "Resume all");
            ActivityChevron.Data = Visuals.Icon(open ? "IcChevronDown" : "IcChevronUp");
            string does = open ? Words.Get("Close the tasks") : Words.Get("Show running and waiting tasks");
            ActivityButton.ToolTip = TaskSummary.Length > 0 ? TaskSummary + "\n" + does : does;
            AutomationProperties.SetName(ActivityButton, string.Join(". ", new[] { Words.Get("Tasks"), TaskSummary, does }.Where(text => text.Length > 0)));
            ShowPeek();
        }

        /// <summary>Over the page the list ends where the strip along its bottom begins: the button that does what the page is for, and
        /// what is chosen, are never under it.  A page has its strip only while there is something to say in it.</summary>
        void AboveStrip(object sender, EventArgs e)
        {
            var strip = Settings.Current.KeepTasksOpen ? null : StripAt(24) ?? StripAt(HostInUse.ActualWidth - 24);
            var room = new Thickness(0, 0, 0, strip?.ActualHeight ?? 0);
            if (TasksRoom.Margin != room) TasksRoom.Margin = room;
        }

        FrameworkElement StripAt(double x)
        {
            var strip = FindResource("PageStrip");
            // (what is not shown is hit all the same, where it stood last)
            DependencyObject at = null;
            VisualTreeHelper.HitTest(HostInUse, part => part is UIElement { IsVisible: false } ? HitTestFilterBehavior.ContinueSkipSelfAndChildren : HitTestFilterBehavior.Continue, hit =>
            {
                at = hit.VisualHit;
                return HitTestResultBehavior.Stop;
            }, new PointHitTestParameters(new Point(x, HostInUse.ActualHeight - 6)));
            while (at != null && (at as Border)?.Style != strip) at = VisualTreeHelper.GetParent(at);
            return at as FrameworkElement;
        }

        /// <summary>One went on elsewhere: a list that lies over the page is not left there, where it would seem to be a part of the next one.</summary>
        void LeaveTasks()
        {
            if (!Settings.Current.KeepTasksOpen) _tasksOpen = false;
        }

        void TasksGone()
        {
            if (_tasksUp) return;   // (opened again meanwhile)
            TasksPane.Visibility = Visibility.Collapsed;
            TaskLists.Height = double.NaN;
        }

        void ShowSpent()
        {
            foreach (ToolActivity row in ToolActivities.Children) row.ShowSpent();
        }

        double RunningNeed()
        {
            RunningTasks.UpdateLayout();   // (measured without an end to its height, as it scrolls)
            return RunningTasks.DesiredSize.Height;
        }

        double WaitingNeed() => WaitingRows.Visibility == Visibility.Visible ? WaitingTasks.HeightFor(WaitingShown) : 0;

        int WaitingCount => _slots.Count(slot => slot.Waiting);
        int WaitingShown => Settings.Current.QueueRows > 0 ? Math.Min(Settings.Current.QueueRows, WaitingCount) : WaitingCount;

        /// <summary>What runs within this height: all of it, or as many as there is room for, none of them cut.</summary>
        double WholeRows(double most)
        {
            double need = RunningNeed();
            if (need <= most || LocationsOpen) return Math.Min(need, most);
            double fits = ScanFooter.Visibility == Visibility.Visible ? ScanFooter.ActualHeight : 0;
            foreach (ToolActivity row in ToolActivities.Children)
            {
                if (fits > 0 && fits + row.ActualHeight > most) break;
                fits += row.ActualHeight;
            }
            return Math.Min(fits, most);
        }

        bool LocationsOpen => ScanLocationsProgress.Rows.Visibility == Visibility.Visible;

        void OpenTasks()
        {
            ScanLocationsProgress.Rows.MaxHeight = RootGrid.ActualHeight * 0.3;
            SizeTasks(TasksNeed());
        }

        /// <summary>As the user left it, or as high as what is in it, within reason and with no row of it cut.  With a scan's locations
        /// unfolded always high enough to read them.</summary>
        double TasksNeed()
        {
            double left = Settings.Current.TasksHeight;
            if (TaskSummary.Length == 0 && !(left > 0 && Settings.Current.KeepTasksOpen)) return 0;   // nothing runs: its head says so
            if (left > 0 && !LocationsOpen) return InWindow(left);
            double most = Settings.Current.QueueRows > 0 ? InWindow(double.MaxValue) : Math.Max(left, RootGrid.ActualHeight * 0.45);
            double waiting = WaitingNeed(), running = WholeRows(RunningRoom(most));
            if (running + waiting > most) waiting = WaitingTasks.HeightFor(Math.Max(1, WaitingTasks.RowsIn(most - running)));
            // (a scan's strip takes a line more for a long name or a note: its Stop must not move for a scroll bar then)
            return InWindow(Math.Max(Math.Max(left, ScanFooter.Visibility == Visibility.Visible ? 128 : 96), running + waiting));
        }

        // what runs and what waits each get what they need, else half; a queue the user made higher leaves one task that runs
        double RunningRoom(double height) => Math.Max(Settings.Current.QueueRows > 0 ? 60 : height / 2, height - WaitingNeed());

        double InWindow(double height) => height <= 0 ? 0 : Math.Max(60, Math.Min(Math.Max(60, RootGrid.ActualHeight * 0.6), height));

        /// <summary>More came while it was open: as high as it would open now, at once or as soon as the pointer is where nothing moves
        /// from under it.  It gets lower only with nothing left in it: a task that goes leaves the Stop of the others where it is.</summary>
        void FitTasks()
        {
            double need = TasksNeed(), more = need - TaskLists.Height, at = Mouse.GetPosition(TasksPane).Y;
            // (over the page it covers a strip more of it, under the page all of the page gets lower)
            bool empty = more < -0.5 && TaskSummary.Length == 0;
            _tasksFit = empty ? TasksPane.IsMouseOver :
                more > 0.5 && RootGrid.IsMouseOver && at < TasksPane.ActualHeight && (Settings.Current.KeepTasksOpen || at > -more - 12);
            SizeTasks((empty || more > 0.5) && !_tasksFit ? need : TaskLists.Height);
        }

        int _queueRows;   // so many waiting tasks are in view

        /// <summary>More or fewer of the waiting tasks in view: the whole panel gets as much higher, as far as the window lets it, then
        /// what runs gives way.</summary>
        void SizeQueue(int more)
        {
            int rows = Math.Max(1, Math.Min(WaitingCount, _queueRows + more)), was = _queueRows;
            if (rows == was) return;
            double height = TaskLists.Height, free = height - ToolDetailsHost.ActualHeight - WaitingRows.ActualHeight;
            double change = WaitingTasks.HeightFor(rows) - WaitingTasks.HeightFor(was);
            Settings.Current.QueueRows = rows;
            SizeTasks(change < 0 ? height + change : Math.Max(height, height + change - Math.Max(0, free)));
        }

        void QueueSized(bool itself)
        {
            if (itself) Settings.Current.QueueRows = 0;
            if (Settings.Current.TasksHeight > 0) Settings.Current.TasksHeight = itself ? 0 : (int)TaskLists.Height;
            if (itself) SizeTasks(TasksNeed());
            Settings.Current.Save();
        }

        void SizeTasks(double height)
        {
            TaskLists.Height = height = InWindow(height);
            // each scrolls on its own, and so do the scan's locations: they get what the rest of what runs leaves them
            double running = RunningRoom(height);
            var locations = ScanLocationsProgress.Rows;
            if (LocationsOpen) locations.MaxHeight = Math.Max(74, running - (RunningNeed() - locations.ActualHeight));
            // no row is cut at any height: what is too little for one stays empty
            double shown = WholeRows(running);
            ToolDetailsHost.MaxHeight = RunningNeed() > running ? shown : running;
            _queueRows = Math.Min(WaitingShown, WaitingTasks.RowsIn(height - shown));
            WaitingRows.MaxHeight = WaitingTasks.HeightFor(_queueRows);
        }

        /// <summary>A line more in a row (the file it is at, a speed) leaves the last row whole all the same.</summary>
        void ToolActivities_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.HeightChanged && TasksPane.Visibility == Visibility.Visible && !double.IsNaN(TaskLists.Height)) SizeTasks(TaskLists.Height);
        }

        bool ScanInPeek => ScanFooter.Visibility == Visibility.Visible && !_tasksUp;

        /// <summary>The Pause of everything that runs and can pause.</summary>
        ToggleButton[] Pauses() => ToolActivities.Children.OfType<ToolActivity>().Select(row => row.PauseToggle)
            .Concat(ScanFooter.Visibility == Visibility.Visible ? new[] { PauseScan } : Array.Empty<ToggleButton>())
            .Where(p => p.IsEnabled && p.Visibility == Visibility.Visible).ToArray();

        /// <summary>A task was added: Tasks in the status line lights up for a moment.  Nothing opens and nothing moves.</summary>
        void TaskAdded()
        {
            if (_tasksOpen || IsClosed) return;
            ActivityButton.SetResourceReference(BackgroundProperty, "AccentSoft");
            if (_tasksLit == null)
            {
                _tasksLit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
                _tasksLit.Tick += (s, e) =>
                {
                    _tasksLit.Stop();
                    ActivityButton.ClearValue(BackgroundProperty);
                };
            }
            _tasksLit.Stop();
            _tasksLit.Start();
        }

        void PauseAll_Click(object sender, RoutedEventArgs e)
        {
            var pauses = Pauses();
            bool pause = pauses.Any(p => p.IsChecked != true);
            foreach (var p in pauses) p.IsChecked = pause;
            ShowTasks();
        }

        // (a card that was minimized is not on its page any more, and Overview does not show its own)
        // An open progress card replaces the small preview. Its row stays available in Tasks.
        bool NeedsPreview(ToolActivity row) => row.Visibility == Visibility.Visible &&
            !_cards.Any(c => c.Row == row && (BusyOverlay.Content == c || c.Place != null && c.Page == _current));

        bool OnItsPage(ToolActivity row) => row.Page == _current && row.Page != "home" && !_cards.Any(card => card.Row == row);

        /// <summary>The bar at the top of the page: the same one on every page for whatever loads there, and on all of them while
        /// drives are scanned or refreshed.  What it is and how far, the status line says.</summary>
        void ShowWork()
        {
            bool Runs(ToolActivity row) => NeedsPreview(row) && !row.Paused && (row.Page == PageUnder || row.Page == "home");
            bool works = ScanFooter.Visibility == Visibility.Visible && PauseScan.IsChecked != true || ToolActivities.Children.OfType<ToolActivity>().Any(Runs) ||
                ViewHost.Content is DependencyObject page && Loading.GetShowBar(page);
            WorkBar.Visibility = works && !PageLoadingBar.IsVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>What runs, in the status line, while neither its card nor its row is on screen: the scan first, then the task
        /// started last, one of another page before those of this one.</summary>
        void ShowPeek()
        {
            ShowWork();
            var rows = ScanInPeek || _tasksOpen ? null : ToolActivities.Children.OfType<ToolActivity>().Where(NeedsPreview).ToList();
            var task = rows?.LastOrDefault(row => !OnItsPage(row)) ?? rows?.LastOrDefault();
            bool here = task != null && task.Page == PageUnder && !_cards.Any(card => card.Row == task);
            PageSign.Visibility = here ? Visibility.Collapsed : Visibility.Visible;   // (it would say the same twice)
            if (task != _peek)
            {
                if (_peek != null) _peek.Changed -= ShowPeek;
                _peek = task;
                if (task != null) task.Changed += ShowPeek;
            }
            bool scan = ScanInPeek, shown = scan || task != null;
            TaskPeek.Visibility = PeekMeter.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            if (!shown) return;
            string text = task != null ? here ? task.Doing : task.Brief : ScanTitle.Text + (ScanPct.Text.Length > 0 ? " " + ScanPct.Text : "");
            if (!Equals(PeekOpen.Content, text)) PeekOpen.Content = text;
            bool paused = task != null ? task.Paused : PauseScan.IsChecked == true;
            var meter = task != null ? task.Meter : ScanMeter;
            // paused, a line in the amber of its badge that stands still, whole when nobody knows how far it is
            bool unknown = meter.IsIndeterminate;
            if (unknown && !paused) PeekMeter.Visibility = Visibility.Collapsed;   // (the turning sign beside the name says that much)
            PeekMeter.Value = unknown && paused ? 1 : meter.Value;
            PeekMeter.SetResourceReference(ForegroundProperty, paused ? "Warning" : "Water");
            Loading.SetHeld(PeekMeter, paused);
            PeekFast.Visibility = scan ? SwitchToInstant.Visibility : Visibility.Collapsed;
            PeekSpinner.Visibility = paused ? Visibility.Collapsed : Visibility.Visible;
            PeekPaused.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
            var pause = task != null ? task.PauseToggle : PauseScan;
            PeekPause.IsChecked = paused;
            PeekPause.IsEnabled = pause.IsEnabled;
            PeekPause.Visibility = pause.Visibility;
            PeekPause.ToolTip = pause.ToolTip ?? pause.Content;
            AutomationProperties.SetName(PeekPause, PeekPause.ToolTip as string ?? "");
            var stop = task != null ? task.StopButton : StopScan;
            PeekStop.IsEnabled = stop.IsEnabled;
            PeekStop.Visibility = stop.Visibility;
            PeekStop.ToolTip = stop.ToolTip ?? stop.Content;
            AutomationProperties.SetName(PeekStop, PeekStop.ToolTip as string ?? "");
        }

        void PeekOpen_Click(object sender, RoutedEventArgs e)
        {
            if (_peek != null) _peek.Open();
            else ActivityButton_Click(sender, e);
        }

        void PeekPause_Click(object sender, RoutedEventArgs e)
        {
            var pause = _peek != null ? _peek.PauseToggle : PauseScan;
            pause.IsChecked = PeekPause.IsChecked;
            ShowPeek();
        }

        void PeekStop_Click(object sender, RoutedEventArgs e) =>
            (_peek != null ? _peek.StopButton : StopScan).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        static string Counts(int running, int paused, int queued)
        {
            string summary = running > 0 ? string.Format(Words.Get("{0} running"), running) : "";
            if (paused > 0) summary += (summary.Length > 0 ? ", " : "") + string.Format(Words.Get("{0} paused"), paused);
            if (queued > 0) summary += (summary.Length > 0 ? ", " : "") + string.Format(Words.Get("{0} queued"), queued);
            return summary;
        }

        void ActivityButton_Click(object sender, RoutedEventArgs e)
        {
            if (_tasksOpen) CloseTasks();
            else
            {
                _tasksOpen = true;
                ShowTasks();
            }
        }

        void CloseTasks_Click(object sender, RoutedEventArgs e) => CloseTasks();

        void CloseTasks()
        {
            _tasksOpen = false;
            ShowTasks();
        }

        void KeepTasks_Click(object sender, RoutedEventArgs e)
        {
            Settings.Current.KeepTasksOpen = KeepTasks.IsChecked == true;
            Settings.Current.Save();
            ShowTasks();
        }

        void TasksGrip_DragDelta(object sender, DragDeltaEventArgs e) =>
            SizeTasks(TaskLists.Height - e.VerticalChange);

        void TasksGrip_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            Settings.Current.TasksHeight = (int)TaskLists.Height;
            Settings.Current.Save();
        }

        /// <summary>As high as what is in it again.</summary>
        void TasksGrip_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            Settings.Current.TasksHeight = 0;
            SizeTasks(TasksNeed());
            Settings.Current.Save();
        }

        void CloseActivityList()
        {
            _loadDelay?.Stop();
            ClearTransfers();
            foreach (var run in _scansBehind.Values.ToArray()) run.Stop.Cancel();
            foreach (var slot in _slots.ToArray()) if (slot.Waiting) slot.Remove();
            foreach (var view in _views.Values) Loading.Observe(view, null);
        }
    }
}
