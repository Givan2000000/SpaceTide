using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;

namespace Spacetide.UI
{
    /// <summary>Review the source and destination before starting an Explorer transfer.</summary>
    internal partial class TransferWindow : Window
    {
        readonly bool _move, _paste;
        bool _applyToAll, _replaceApproved, _closeOnSuccess, _automatic;
        readonly string[] _sources;
        readonly CopyReadAhead _readAhead;
        const string DropEffect = "Preferred DropEffect";
        // How many of the sources are folders, as File Explorer said it, or -1 (Core.PickedKinds).
        readonly int _folders = -1;
        string Selection => _sources.Length == 1 ? Path.GetFileName(_sources[0]) : Views.ToolList.Picked(_sources.Length, _folders);
        readonly ProgressEstimate _estimate = new ProgressEstimate(window: 10);
        readonly WorkPause _pause = new WorkPause();
        CancellationTokenSource _stop;
        bool _finished, _showingQueue, _filesShown;
        // A copy done and not checked, while Verify offers to check it (CopyResult.CheckLater), with its plan, progress,
        // files and speed, and how long it took. Let go when the window closes.
        CopyResult _checkable;
        // The write check of a copy that finished early (ConfirmWrites), which Verify waits for: it holds each file.
        Task _confirming;
        (CopyPlan Plan, CopyProgress Progress, TransferRows Rows, TransferSpeed Speed, TimeSpan Took) _copied;
        volatile PasteQueue _queue;
        OnTheirWay _going;

        internal static TransferWindow Paste(string destination, Action preparePrompt, out string problem, bool applyToAll = false)
        {
            problem = "Copy or cut files or folders in File Explorer first.";
            try
            {
                TransferWindow window;
                string[] paths;
                bool move;
                int folders;
                if (ShellIntegration.FromShortcut)
                {
                    uint.TryParse(Environment.GetEnvironmentVariable(ShellIntegration.ClipboardGeneration), out uint sequence);
                    FileDrop.Capture(sequence, true, out paths, out move, out folders);
                }
                else
                {
                    var data = Clipboard.GetDataObject();
                    paths = FileDrop.Read(data, convert: false);
                    folders = FileDrop.Folders(data, paths?.Length ?? 0);
                    move = IsCut(data);
                }
                if (TransferSources(paths) is string[] picked)
                {
                    // A cut pasted into the folder it is in changes nothing, as in File Explorer: nothing to show either.
                    if (move && CopyPlan.Elsewhere(picked, destination).Length == 0)
                    {
                        problem = null;
                        return null;
                    }
                    if (Forwarded(picked, destination, ShellIntegration.PasteInFront(ExplorerPaste.Foreground), out string[] rest))
                    {
                        problem = null;
                        return null;
                    }
                    if (rest.Length != picked.Length)
                    {
                        paths = rest;
                        folders = -1;   // (which of those left out were folders is not known)
                    }
                }
                window = FromFiles(paths, move, destination, preparePrompt, folders);
                window?.ConfigurePaste(applyToAll, Settings.Current.PasteAsks && !ShellIntegration.FromShortcut, Settings.Current.PasteReport);
                return window;
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidOperationException)
            {
                problem = ex.Message;
                return null;
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                problem = "The Windows clipboard is unavailable. Try copying again.";
                return null;
            }
        }

        // Items already on their way to this folder in another transfer, waiting or copying, are not sent there again
        // (OnTheirWay): `rest` is what is left. A paste of nothing else adds no window, and returns true: the window of
        // the transfer that takes them comes out of the taskbar if it was there, and to the front when the paste may.
        internal static bool Forwarded(string[] picked, string destination, bool front, out string[] rest)
        {
            rest = OnTheirWay.Rest(picked, destination, out var by);
            if (rest.Length > 0) return false;
            if (by.Window != IntPtr.Zero && IsWindow(by.Window))
            {
                if (IsIconic(by.Window)) ShowWindow(by.Window, 9);   // SW_RESTORE
                if (front) SetForegroundWindow(by.Window);
            }
            return true;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);

        internal async void ShowPaste()
        {
            if (!_automatic) { Show(); return; }
            // Start the worker before showing progress. A fast clean transfer closes
            // without creating a visible window. Keep errors and requested reports.
            var transfer = Transfer();
            await Task.WhenAny(transfer, Task.Delay(100));
            if (!transfer.IsCompleted || !_finished || Summary.Visibility == Visibility.Visible)
            {
                ShowActivated = ShellIntegration.PasteInFront(ExplorerPaste.Foreground);
                Show();
                _going?.Shown(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            }
            await transfer;
        }

        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);
            Reading.SetLetters(this, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        protected override void OnDpiChanged(DpiScale before, DpiScale now)
        {
            base.OnDpiChanged(before, now);
            Reading.SetLetters(this, now.PixelsPerDip);
        }

        void ConfigurePaste(bool applyToAll, bool ask, bool report)
        {
            _applyToAll = applyToAll;
            _replaceApproved = !ask && ShellIntegration.ReplaceApproved(applyToAll);
            _closeOnSuccess = !report;
            _automatic = !ask;
            if (_automatic) ShowActivated = false;
        }

        internal static string[] TransferSources(string[] paths)
        {
            if (paths == null || paths.Length == 0) return null;
            var sources = new string[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                sources[i] = ShellIntegration.TransferPath(paths[i]);
                if (sources[i] == null) return null;
            }
            return sources;
        }

        // Take a snapshot once. Do not interpret clipboard text as paths or infer a cut from a combination of flags.
        static TransferWindow FromClipboard(IDataObject data, string[] paths, string destination, Action preparePrompt)
            => FromFiles(paths, IsCut(data), destination, preparePrompt);

        static TransferWindow FromFiles(string[] paths, bool move, string destination, Action preparePrompt, int folders = -1)
        {
            var sources = TransferSources(paths);
            if (sources == null) return null;
            if (move) sources = CopyPlan.Elsewhere(sources, destination);   // (what is there already stays as it is)
            if (sources.Length != paths.Length) folders = -1;               // (which of those were folders is not known)
            var ahead = new CopyReadAhead();
            if (!move && sources.Length <= CopyReadAhead.MaxFiles) ahead.Schedule(sources, destination, paste: true);
            preparePrompt?.Invoke();
            return new TransferWindow(sources, move, destination, ahead, folders);
        }

        static bool IsCut(IDataObject data)
        {
            if (data.GetData(DropEffect, false) is MemoryStream effect && effect.Length >= 4)
            {
                // Explorer stores a DWORD. The clipboard allocation may include trailing padding.
                var bytes = new byte[4];
                effect.Position = 0;
                return effect.Read(bytes, 0, bytes.Length) == 4 && BitConverter.ToUInt32(bytes, 0) == (uint)DragDropEffects.Move;
            }
            return false;
        }

        // No selection is safe to process after a settings or clipboard error.
        internal TransferWindow(string problem)
        {
            InitializeComponent();
            Title = "SpaceTide";
            ShowActivated = false;
            Choices.Visibility = Go.Visibility = Origin.Visibility = Visibility.Collapsed;
            Finish(Words.Get("Transfer interrupted"), problem);
        }

#if TESTS
        internal TransferWindow(string source, bool move) : this(new[] { source }, move, null) { }
#endif

        TransferWindow(string[] sources, bool move, string destination, CopyReadAhead ahead = null, int folders = -1)
        {
            _readAhead = ahead ?? new CopyReadAhead();
            _folders = folders;
            InitializeComponent();
            DockPanel.SetDock(FilePanel.Skip, Dock.Right);
            At.Children.Insert(0, FilePanel.Skip);
            _filesShown = Settings.Current.PasteShowFiles;
            ShowFilesState();
            _paste = destination != null;
            bool verify = move ? Settings.Current.VerifyMoves : Settings.Current.PasteVerify;
            if (_paste) verify = ShellIntegration.VerifyPaste(verify, move);
            Verify.IsChecked = verify;
            if (_paste) ClashHint.Text = Words.Get("Ask before replacing files with the same name.");
            _move = move;
            _sources = sources;
            string action = Words.Get(move ? "Move" : "Copy");
            Go.Content = action;
            Title = "SpaceTide - " + action;
            ShowSelection();
            if (move)
            {
                Mark.Data = (System.Windows.Media.Geometry)FindResource("IcArrowRight");
                Verify.Content = Words.Get(verify ? "Verify each copy before removing the original" :
                    Settings.Current.SkipMoveFlush ? "Moves are not verified. Originals may be deleted before their copies are fully saved." :
                    "Moves are not verified. A damaged copy could go undetected.");
                FastCopy.Visibility = Visibility.Collapsed;
                Verify.IsEnabled = false;
            }
            else
            {
                Views.CopyView.OfferFastCopy(FastCopy);
                if (Settings.Current.Icons != IconTheme.SpaceTide) Mark.Data = IconThemes.Sample(Settings.Current.Icons, "IcCopy");
            }
            FolderBox.TakesPaths(Destination);
            if (destination == null) Loaded += (s, e) => Destination.Focus();
            else Destination.Text = destination;
            if (!move)
            {
                void Prepare()
                {
                    if (_stop == null && !_finished && IsVisible && _sources.Length <= CopyReadAhead.MaxFiles &&
                        (Verify.IsChecked == true || FastCopy.IsChecked != true))
                        _readAhead.Schedule(_sources, Destination.Text);
                    else _readAhead.Stop();
                }
                Loaded += (s, e) => Prepare();
                Destination.TextChanged += (s, e) => Prepare();
                Verify.Checked += (s, e) => Prepare();
                Verify.Unchecked += (s, e) => Prepare();
                FastCopy.Checked += Dialogs.ConfirmBackgroundWrites;
                FastCopy.Checked += (s, e) => Prepare();
                FastCopy.Unchecked += (s, e) => Prepare();
                Closed += (s, e) =>
                {
                    _readAhead.Stop();
                    _checkable = null;
                    _copied = default;
                };
            }
        }

        // What was picked and where it comes from, never an item one by one (as the paste's question says it).
        void ShowSelection()
        {
            Headline.Text = Selection;
            Origin.Visibility = Visibility.Visible;
            Headline.ToolTip = Origin.ToolTip = Origin.Text = _sources.Length == 1 ? _sources[0] : Views.ToolList.From(_sources);
        }

        void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        void Browse(object sender, RoutedEventArgs e)
        {
            // The standalone Paste window starts with only transfer preferences. The picker also uses the local profile.
            if (Application.Current.MainWindow == this) Settings.Load();
            string folder = FolderPicker.Pick(this, Words.Get("Choose a destination folder"), Destination.Text);
            if (folder != null) Destination.Text = folder;
        }

        void DestinationChanged(object sender, RoutedEventArgs e)
        {
            if (Go == null) return;
            Go.IsEnabled = !string.IsNullOrWhiteSpace(Destination.Text);
            Problem.Visibility = Visibility.Collapsed;
        }

        void WindowKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Destination.IsKeyboardFocused && Go.IsVisible && Go.IsEnabled)
            {
                e.Handled = true;
                Start(Go, e);
                return;
            }
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
        }

        void Dismiss(object sender, RoutedEventArgs e) => Close();

        void ClosingWindow(object sender, CancelEventArgs e)
        {
            if (_stop == null) return;
            // The worker may still be checking a copy or finishing a move. Let it report the actual outcome.
            e.Cancel = true;
            if (_stop.IsCancellationRequested) return;
            _readAhead.Stop();
            _stop.Cancel();
            _going?.Dispose();      // (the same items pasted again now are a paste of their own)
            _pause.Set(false);
            Cancel.IsEnabled = Pause.IsEnabled = false;
            FilePanel.Running = false;
            FilePanel.Enable();
            Estimate.Text = Words.Get("Stopping…");
        }

        void TogglePause(object sender, RoutedEventArgs e)
        {
            if (_showingQueue)
            {
                var waiting = _queue;
                if (waiting != null && waiting.Waiting) waiting.StartNow = true;
                return;
            }
            _pause.Set(!_pause.Paused);
            Pause.Content = _pause.Paused ? Words.Get("Resume") : Words.Get("Pause");
            _estimate.Reset();
            Estimate.Text = _pause.Paused ? Words.Get("Paused") : "";
            Tint(_pause.Paused ? "Warning" : null);
        }

        // How far the transfer is, in the color of its state: null as it runs.
        void Tint(string state)
        {
            if (state == null) Bar.ClearValue(ForegroundProperty);
            else Bar.SetResourceReference(ForegroundProperty, state);
        }

        void BeginProgress(string target)
        {
            Choices.Visibility = Go.Visibility = Visibility.Collapsed;
            Meter.Visibility = Visibility.Visible;
            // The app's own bars, by the same choice (Windows: the sweep, which this window has in place of the system's bar).
            // As the app's, they move whatever Windows' animation effects are: Static is the bar that never moves.
            Loading.SetMotion(Bar, Motion());
            Bar.IsIndeterminate = true;
            Tint(null);
            Headline.Text = _move ? Words.Get("Preparing to move") : Words.Get("Preparing to copy");
            Origin.Visibility = Visibility.Visible;
            (_shownName, _shownTarget) = (null, target);
            Origin.Text = Selection + "  →  " + target;
            Origin.ToolTip = (_sources.Length == 1 ? _sources[0] : Selection) + "\n" + target;
            // (in full at the top of its activity, Show activity)
            FilePanel.Paths.Text = (_sources.Length == 1 ? _sources[0] : Selection + "\n" + Views.ToolList.From(_sources)) + "\n→ " + target;
            Count.Text = Words.Get("Checking files and available space…");
            Cancel.Content = Words.Get("Stop");
        }

        static BarMotion Motion() => SystemParameters.HighContrast ? BarMotion.Still : Settings.Current.ShownBar switch
        {
            TransferBar.Still => BarMotion.Still, TransferBar.Blocks => BarMotion.Blocks, TransferBar.Chomper => BarMotion.Chomper,
            _ => BarMotion.Sweep
        };

        void Display(string title, double fraction, string count, string speed, string estimate)
        {
            Headline.Text = title;
            Bar.IsIndeterminate = fraction < 0;
            Bar.Value = Math.Max(0, fraction);
            Percent.Text = Format.Done(fraction);
            Count.Text = count;
            Speed.Text = speed;
            Estimate.Text = estimate;
        }

        /// <summary>A copy that finished early: its files are sent to the drive (WriteCheck), and those it refuses named,
        /// in this window while it is open.</summary>
        async Task ConfirmWrites(System.Collections.Generic.List<string> files, int diskSenders)
        {
            var failed = await WriteCheck.Start(files, diskSenders);
            if (failed.Count == 0) return;
            var (summary, details) = CopyStatus.Unwritten(failed);
            TransferHere.Keep("copy", summary, failed);
            if (IsVisible && _finished) Finish(summary, details);
            else Dialogs.Info(IsVisible ? this : null, summary, details, review: true);
        }

        /// <summary>The end of a transfer in the window that showed its progress: the bar still, as far as it got, in green
        /// once it did all it was asked (<paramref name="well"/>) or in the care colour with something to review; its count
        /// (null: as it last was), its speed on average and the time it took where they were while it copied.</summary>
        void Ended(string count, string speed, string took, double fraction, bool well, bool trouble)
        {
            Loading.SetMotion(Bar, BarMotion.Still);
            Bar.IsIndeterminate = false;
            Bar.Value = Math.Max(0, fraction);
            Percent.Text = Format.Done(fraction);
            Tint(well ? "SuccessFill" : trouble ? "Warning" : null);
            if (count != null) Count.Text = count;
            Speed.Text = speed;
            Estimate.Text = "";
            Clock.Text = took;
        }

        string Took(Stopwatch watch) => Format.Duration(watch.Elapsed - _pause.Held);

        void Finish(string title, string text)
        {
            _finished = true;
            _shownName = null;
            if (_sources != null) Origin.Text = Selection + "  →  " + Destination.Text;
            Headline.Text = title;
            // A transfer that showed its progress keeps it, in the same places (see Ended): one window from its first file
            // to its report, the report under the count where the choices made while it copied were.
            bool kept = Meter.Visibility == Visibility.Visible;
            Pause.Visibility = VerifyAfter.Visibility = Visibility.Collapsed;
            if (!kept) FilePanel.Visibility = FilesToggle.Visibility = Visibility.Collapsed;
            else if (FilePanel.Count > 0) FilePanel.Finish();
            Summary.Visibility = Visibility.Visible;
            Report.Text = text;
            if (!kept) Estimate.Text = Percent.Text = Clock.Text = "";
            Cancel.Content = Words.Get("OK");
            Cancel.IsEnabled = true;
            if (IsActive) Cancel.Focus();
        }

        // Show activity: the paths, the speed so far and the files of the transfer, below the buttons, the window growing
        // down for them.
        // Kept for the next transfer too, as Windows keeps its details and as the helper's window does (PasteShowFiles).
        void ToggleFiles(object sender, RoutedEventArgs e)
        {
            _filesShown = !_filesShown;
            Settings.Current.PasteShowFiles = _filesShown;
            Settings.Current.Save();
            ShowFilesState();
            FilePanel.Visibility = _filesShown ? Visibility.Visible : Visibility.Collapsed;
            ShowCurrent(Destination.Text);
            KeepOnScreen();
        }

        string _shownName, _shownTarget;

        void ShowCurrent(string target)
        {
            string name = FilePanel.Refresh();
            if (_finished || name == _shownName && target == _shownTarget) return;
            (_shownName, _shownTarget) = (name, target);
            Origin.Text = (name ?? Selection) + "  →  " + target;
        }

        // Show activity, once the transfer has its files, with it open as it was left (PasteShowFiles); also when the
        // transfer ended before the window showed it, so every finished transfer can show its files.
        void ShowList(TransferRows rows, TransferSpeed speed)
        {
            if (rows == null || rows.Count == 0 || FilePanel.Shows(rows)) return;
            FilePanel.Show(rows, speed, _move);
            FilesToggle.Visibility = Visibility.Visible;
            if (!_filesShown) return;
            FilePanel.Visibility = Visibility.Visible;
            ShowCurrent(Destination.Text);
            KeepOnScreen();
        }

        // The window grown down for the list stays on the screen.
        void KeepOnScreen() => Dispatcher.BeginInvoke(new Action(() =>
        {
            var screen = MainWindow.ScreenOf(this);
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleY, bottom = screen.Bottom / scale;
            if (Top + ActualHeight > bottom) Top = Math.Max(screen.Top / scale, bottom - ActualHeight);
        }), DispatcherPriority.Loaded);

        void ShowFilesState()
        {
            FilesWord.Text = Words.Get(_filesShown ? "Hide activity" : "Show activity");
            FilesMark.Data = (Geometry)FindResource(_filesShown ? "IcChevronUp" : "IcChevronDown");
        }

        async void Start(object sender, RoutedEventArgs e) => await Transfer();

        // Verify, offered once a copy that was not checked is done.
        void Offer(CopyResult result, CopyPlan plan, CopyProgress progress, TransferRows rows, TransferSpeed speed, TimeSpan took)
        {
            _checkable = result.CheckLater != null && plan != null ? result : null;
            _copied = _checkable != null ? (plan, progress, rows, speed, took) : default;
            Recheck.Visibility = _checkable != null ? Visibility.Visible : Visibility.Collapsed;
        }

        async void CheckNow(object sender, RoutedEventArgs e) => await CheckCopies();

        // Verify: the copies of a finished copy are checked now, in this window, each file in its list as it is checked,
        // with Pause and Stop as while it copied. Stopped, it can be checked again.
        async Task CheckCopies()
        {
            var copy = _checkable;
            var check = copy?.CheckLater;
            if (check == null || _stop != null) return;
            var (plan, progress, rows, speed, took) = _copied;
            _checkable = null;
            using var stop = _stop = new CancellationTokenSource();
            _finished = false;
            _estimate.Reset();
            Recheck.Visibility = Summary.Visibility = Visibility.Collapsed;
            Loading.SetMotion(Bar, Motion());
            Tint(null);
            Pause.Content = Words.Get("Pause");
            Pause.Visibility = Visibility.Visible;
            Cancel.Content = Words.Get("Stop");
            rows?.PrepareCheck();
            if (_filesShown) FilePanel.Refresh();
            Display(Words.Get("Verifying"), 0, "", "", "");
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += (s, e) =>
            {
                // (until the check has begun, what the window says is what it said when it began)
                if (stop.IsCancellationRequested || _pause.Paused || progress.Phase != 4) return;
                var sample = CopyStatus.Read(plan, progress, TimeSpan.Zero);
                ShowCurrent(Destination.Text);
                Display(sample.Title, sample.Fraction, sample.Count, sample.Speed,
                    _estimate.Sample(sample.Fraction, progress.VerificationTime().TotalSeconds, phase: sample.Title));
                Clock.Text = TransferSpeed.Clock((long)(took + progress.VerificationTime()).TotalSeconds);
            };
            timer.Start();
            try
            {
                // A copy that finished early is checked once it is on the drive: its write check holds each file until then
                // (a large file on a hard drive for seconds), and a check that met it would find the copy held. Stopped
                // meanwhile, it can be checked again, as after a check stopped on its way.
                if (_confirming is { IsCompleted: false } writing)
                    await Task.WhenAny(writing, Task.Delay(Timeout.Infinite, stop.Token));
                if (!stop.IsCancellationRequested)
                    await Task.Run(() => WorkPause.Run(_pause, () => check(stop.Token, progress)));
                // (it took as long as it copied, and then as long as it was checked)
                var ended = CopyStatus.Ended(copy, plan, progress, took + (progress.VerificationTime?.Invoke() ?? TimeSpan.Zero));
                bool incomplete = copy.Failed + copy.Kept + copy.Skipped + copy.LinksLeft + copy.StreamsLost > 0;
                timer.Stop();
                if (_filesShown) FilePanel.Refresh();
                Ended(ended.Count, ended.Speed, ended.Took, 1, well: !incomplete, trouble: incomplete);
                Finish(CopyStatus.Title(copy),
                    ended.Notes + (string.IsNullOrEmpty(ended.Details) ? "" : "\n\n" + ended.Details));
                Offer(copy, plan, progress, rows, speed, took);
            }
            catch (Exception ex)
            {
                Ended(null, "", "", 1, false, true);
                Finish(Words.Get("Transfer interrupted"), CopyStatus.Sentence(ex.Message));
            }
            finally { timer.Stop(); _stop = null; }
        }

        async Task Transfer()
        {
            if (_stop != null || _finished) return;
            string target = Destination.Text.Trim().Trim('"');
            if (!ShellIntegration.AbsolutePath(target))
            {
                Problem.Text = Words.Get(@"Choose a folder or enter its full path, such as E:\Backup.");
                Problem.Visibility = Visibility.Visible;
                if (IsActive) Destination.Focus();
                return;
            }

            if (Wsl.ReadOnly(target) || _move && Array.Exists(_sources, Wsl.ReadOnly))
            {
                Problem.Text = Words.Get(Wsl.ReadOnlyNote);
                Problem.Visibility = Visibility.Visible;
                return;
            }
            using var stop = _stop = new CancellationTokenSource();
            // (from its turn's wait to its end it takes these items there: a paste of them meanwhile adds nothing)
            using var going = _going = OnTheirWay.Publish(_sources, target, new System.Windows.Interop.WindowInteropHelper(this).Handle, _move);
            bool verify = Verify.IsChecked == true || (_move && Settings.Current.VerifyMoves);
            bool wait = Settings.Current.CopyWaitForDrive;
            bool fast = FastCopy.IsChecked == true;
            bool recordUndo = _move && Settings.Current.KeepMoveUndo;
            bool skipFlush = _move && !verify && Settings.Current.SkipMoveFlush;
            long listed = 0, size = 0;
            var watch = Stopwatch.StartNew();
            var progress = new CopyProgress();
            VerifyAfter.Begin(progress, _move, verify);
            var clash = !_paste ? CopyClash.Skip : _replaceApproved ? CopyClash.Replace : CopyClash.Review;
            _replaceApproved = false; // A retry can have a different destination.
            CopyPlan plan = null;
            TransferRows listing = null;
            var recent = new CopyStatus.Recent();
            var speed = new TransferSpeed();
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += (s, e) =>
            {
                if (stop.IsCancellationRequested || _pause.Paused) return;
                var current = Volatile.Read(ref plan);
                bool waiting = _queue?.Waiting == true;
                if (_showingQueue != waiting)
                {
                    _showingQueue = waiting;
                    if (waiting)
                    {
                        Headline.Text = Words.Get("Queued");
                        Count.Text = Words.Get("Waiting for another transfer to finish.");
                        Pause.Content = Words.Get("Start now");
                        Pause.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        BeginProgress(target);
                        Pause.Content = Words.Get("Pause");
                        Pause.Visibility = current != null ? Visibility.Visible : Visibility.Collapsed;
                    }
                }
                if (waiting) return;
                if (current == null)
                {
                    long files = Interlocked.Read(ref listed);
                    if (files > 0) Count.Text = Views.ToolList.Count(files, "file", "files") + ", " + Format.Bytes(Interlocked.Read(ref size));
                    return;
                }
                var active = watch.Elapsed - _pause.Held;
                VerifyAfter.Refresh();
                var sample = CopyStatus.Read(current, progress, active, recent);
                // The graph keeps the speed of the copying itself, over its time without pauses, whether or not it is shown.
                if (progress.Phase == 1 && sample.Fraction >= 0) speed.Add(active.TotalSeconds, sample.Rate);
                ShowCurrent(target);
                Display(sample.Title, sample.Fraction, sample.Count, sample.Speed,
                    _estimate.Sample(sample.Fraction, active.TotalSeconds, phase: sample.Title));
                Clock.Text = TransferSpeed.Clock((long)active.TotalSeconds);
            };
            timer.Start();
            try
            {
                // Keep planning, free-space checks and copying on one worker. A layout pass
                // in the prompt must not delay the first read or block a remote space query.
                BeginProgress(target);
                var result = await Task.Run(() => StuckCalls.Guard(stop.Token, _ =>
                {
                    using var turn = Settings.Current.PasteJobs == Settings.ParallelTransfers ? null : new PasteQueue(_sources, target, Settings.Current.PasteJobs);
                    _queue = turn;
                    turn?.Enter(_sources, target, _move, stop.Token);
                    stop.Token.ThrowIfCancellationRequested();
                    var ready = CopyPlan.Make(_sources, target, clash,
                        Environment.ProcessorCount, stop.Token, (files, bytes) =>
                        {
                            Interlocked.Exchange(ref listed, files);
                            Interlocked.Exchange(ref size, bytes);
                        }, _move, duplicateInPlace: !_move);
                    stop.Token.ThrowIfCancellationRequested();
                    string room = CopyRun.NoRoom(ready);
                    if (room != null) throw new IOException(room);
                    stop.Token.ThrowIfCancellationRequested();
                    bool prepared = _readAhead.Stop();
                    // (as chosen until now: its box can be ticked while it waits its turn)
                    if (!_move) verify = progress.ToBeChecked;
                    bool each = _move ? verify : progress.ChecksEach(ready.Replaced != 0);
                    // The list of its files, for Show activity, and what that list skips: nothing per file until it is shown.
                    var rows = new TransferRows(ready, progress) { CheckedAsCopied = each };
                    // (each file a check after copying finds the same is shown checked in that list)
                    if (!each) progress.FileVerified = rows.Checked;
                    watch.Restart();
                    Volatile.Write(ref listing, rows);
                    Volatile.Write(ref plan, ready);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_stop != stop || _finished || stop.IsCancellationRequested) return;
                        Pause.Visibility = Visibility.Visible;
                        ShowList(rows, speed);
                    }));
                    if (ready.Replaced == 0) ready.Clash = CopyClash.Skip;
                    var options = new CopyOptions
                    {
                        Move = _move, RecordUndo = recordUndo, Verify = each, SkipMoveVerification = _move && !verify,
                        SkipMoveFlush = skipFlush,
                        FileLimit = Settings.Current.CopyThreads,
                        SourcePrepared = prepared, AllowWriteBehind = !_move && !verify && (!wait || fast), NameAtOnce = !verify && !wait, WaitForDrive = wait && !fast, Pause = _pause,
                        Items = rows.Items, KeepForCheck = !_move
                    };
                    if (ready.Clash == CopyClash.Review)
                        options.Review = (item, token) => Dispatcher.Invoke(() =>
                            PasteConflict.Show(new System.Windows.Interop.WindowInteropHelper(this).Handle, item, _applyToAll, token));
                    var done = WorkPause.Run(_pause, () => CopyRun.Run(ready, options, stop.Token, progress));
                    CopyHistory.Record(done, _sources, ready.Target, "explorer", CopyHistory.Replaced(ready), watch.Elapsed - _pause.Held);
                    return done;
                }));
                if (result.Unconfirmed != null) _confirming = ConfirmWrites(result.Unconfirmed, result.DiskSenders);
                TransferHere.Keep("copy", CopyStatus.Title(result), result.Errors, result.ErrorCount);
                var took = watch.Elapsed - _pause.Held;
                var ended = CopyStatus.Ended(result, Volatile.Read(ref plan), progress, took);
                bool incomplete = result.Failed + result.Kept + result.Skipped + result.LinksLeft + result.StreamsLost > 0;
                if (_closeOnSuccess && CopyStatus.Clean(result))
                {
                    _finished = true;
                    _ = Dispatcher.BeginInvoke(new Action(Close));
                    return;
                }
                var reached = Volatile.Read(ref plan);
                ShowList(Volatile.Read(ref listing), speed);
                Ended(ended.Count, ended.Speed, ended.Took,
                    result.Stopped && reached != null ? Math.Max(0, CopyStatus.Read(reached, progress, watch.Elapsed).Fraction) : 1,
                    well: !result.Stopped && !incomplete, trouble: !result.Stopped && incomplete);
                Finish(CopyStatus.Title(result), ended.Notes + (string.IsNullOrEmpty(ended.Details) ? "" : "\n\n" + ended.Details));
                // Verify, on a copy that was not checked: it is checked in this window, file by file in its list.
                Offer(result, reached, progress, Volatile.Read(ref listing), speed, took);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                ShowList(Volatile.Read(ref listing), speed);
                Ended(plan == null ? "" : null, "", Took(watch), plan == null ? 0 : Bar.Value, false, false);
                Finish(Words.Get("Stopped"), plan != null ? Words.Get("Files already copied or moved are kept. Check the destination before trying again.") : Words.Get("No files were changed."));
            }
            catch (Exception ex)
            {
                if (plan != null || stop.IsCancellationRequested)
                {
                    ShowList(Volatile.Read(ref listing), speed);
                    Ended(plan == null ? "" : null, "", Took(watch), plan == null ? 0 : Bar.Value, false, true);
                    Finish(Words.Get("Transfer interrupted"), CopyStatus.Sentence(ex.Message));
                }
                else
                {
                    _showingQueue = false;
                    Pause.Content = Words.Get("Pause");
                    Pause.Visibility = Visibility.Collapsed;
                    Choices.Visibility = Go.Visibility = Problem.Visibility = Visibility.Visible;
                    Meter.Visibility = Visibility.Collapsed;
                    Cancel.Content = Words.Get("Cancel");
                    Cancel.IsEnabled = true;
                    ShowSelection();
                    Problem.Text = CopyStatus.Sentence(ex.Message);
                    if (IsActive) Destination.Focus();
                }
            }
            finally { _readAhead.Stop(); timer.Stop(); VerifyAfter.End(); _stop = null; }
        }
    }
}
