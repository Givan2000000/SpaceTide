using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow : Window
    {
        readonly Dictionary<string, FrameworkElement> _views = new Dictionary<string, FrameworkElement>();
        readonly string[] _args;
        readonly string _startupScan;

        /// <summary>Switches of the window that take no value: a folder to scan may come after them.</summary>
        static readonly string[] PlainSwitches = { "--no-elevate", "--tray" };
        CancellationTokenSource _scanCts;
        ScanProgress _progress;
        readonly DispatcherTimer _scanTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        readonly DispatcherTimer _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
        bool _navSuppress;
        string _current = "";

        public MainWindow(string[] args) : this(args, args == null ? null : ScanArgument(args)) { }

        readonly string _explorerItem;

        internal MainWindow(string[] args, string scan, string explorerItem = null)
        {
            NameRefresh();
            InitializeComponent();
            MoveByTopRows();
            OrderPages();
            ButtonMenu.Under(ViewMenu, BuildViewMenu);
            RootGrid.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(Page_Click));
            WatchKeys();
            WatchUndo();
            ScanLocationsProgress.Opened = OpenTasks;
            WaitingRows.Ordered += OrderQueue;
            WaitingRows.Resizing += more => SizeQueue(more);
            WaitingRows.Resized += QueueSized;
            V.OnClick(ScanFooter, () => { if (BrowseScan.Visibility == Visibility.Visible) BrowseScan_Click(this, null); });
            SourceInitialized += (s, e) =>
            {
                var window = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (window == IntPtr.Zero) return;   // (told to close while it was opening)
                System.Windows.Interop.HwndSource.FromHwnd(window)?.AddHook(WindowsNotification);
                ApplyEdge();
            };
            Tabs.KeyOf = tab => KeyTable.Commands.FirstOrDefault(command => command.Page == tab) is { } opens ? KeyNames.Say(KeyTable.Of(opens).FirstOrDefault()) : null;
            Tabs.FillMenu = items => new PageMenu(items).AddLineThen(Words.Get("Show all tools"), () => SetSimple(!Settings.Current.Simple), !Settings.Current.Simple);
            LocationButton.DrivesNoted += FitPlace;
            AppState.I.FolderChanged += BrowseFolderChanged;
            System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ContentControl.ContentProperty, typeof(ContentControl))
                .AddValueChanged(ViewHost, ViewLocationChanged);
            _args = args ?? new string[0];
            _startupScan = scan;
            _explorerItem = explorerItem;
            RootGrid.SizeChanged += (s, e) => { if (e.WidthChanged) FitSidebarRoom(); };
            TitleBar.SizeChanged += (s, e) => { if (e.WidthChanged) FitOwnTabs(); };
            ApplyScale(initial: true);
            bool timingTest = false;
            PrepareTestWindow(ref timingTest);         // screenshot and timing modes (developer copy only)
            _asksOnClose = !timingTest;
            RefreshStartupReminder();
            ShowKeyRow();
            if (!Settings.Disabled && !Settings.Current.HideAdminNotice && !FastScanOn)
            {
                AdminNotice.Visibility = Visibility.Visible;
                UpdateAdminNotice();
            }
            if (!Settings.Disabled && !timingTest) RestorePlacement();
            Closing += (s, e) =>
            {
                if (!BackgroundTasks.Exiting && System.Windows.Interop.ComponentDispatcher.IsThreadModal)
                {
                    e.Cancel = true;
                    AnswerFirst();
                    return;
                }
                if (_asksOnClose && (HoldsForTasks || AsksAboutTray || AskAboutLinux || _closeWaits))
                {
                    e.Cancel = true;
                    AskThenClose();
                    return;
                }
                // with the notification-area icon on, closing only hides the window (Exit is in the icon's menu)
                if (BackgroundTasks.KeepsRunning && !BackgroundTasks.Exiting && (!timingTest || Arg("--tray-test") != null || Arg("--schedule-test") != null))
                {
                    e.Cancel = true;
                    HideToTray();
                    return;
                }
                LeaveChartRoom();   // the size to remember is the window's own, not the screen's
                if (!timingTest) SavePlacement();
                SaveHistoryNow(ending: true);
                SaveScanOnExit();
            };
            PreviewKeyDown += OnShortcut;
            PreviewKeyUp += OnKeyUp;
            TakeDrops();
            ScanEngine.DeferTidyUp = true;      // memory is tidied up after the results are on screen (TidyUpLater)
            Deactivated += (s, e) => { TidyUpNow(); EndTips(); };
            WatchForRest();
            StateChanged += (s, e) =>
            {
                UpdateMaxState();
                if (WindowState != WindowState.Minimized) _beforeMinimize = WindowState;
                if (WindowState == WindowState.Minimized && IsVisible && BackgroundTasks.KeepsRunning) HideToTray();
            };
            Loaded += OnLoaded;
            // (after what the change itself says)
            void NotSaved(string reason) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsClosed || !IsVisible || Settings.Current.FailureTold) return;
                Settings.Current.FailureTold = true;
                Toast(Words.Get("Could not save settings") + ": " + reason, kind: NoteKind.Failure);
            }));
            Settings.SaveFailed += NotSaved;
            Labels.Failed += NotSaved;
            Closed += (s, e) =>
            {
                IsClosed = true;
                Core.ErrorLog.Added -= ErrorAdded;
                CompareWindow.Open?.Close();
                Settings.SaveFailed -= NotSaved;
                Labels.Failed -= NotSaved;
                Views.RecoverView.DropCopies(Views.RecoverView.Homes());
                PasteHere.End();
                CloseActivityList();
                AppState.I.FolderChanged -= BrowseFolderChanged;
                if (Opening?.FirstLayout == null) Opening?.Stop.Cancel();
                _scanCts?.Cancel();
                _progress?.Pause?.Set(false);   // a check carries on without the window, as it did before it was paused
                foreach (var row in ToolActivities.Children.OfType<Controls.ToolActivity>()) row.Release();   // and so does other work
                System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ContentControl.ContentProperty, typeof(ContentControl))
                    .RemoveValueChanged(ViewHost, ViewLocationChanged);
            };
            _scanTimer.Tick += (s, e) => UpdateScanProgress();
            PageLoadingBar.IsVisibleChanged += (s, e) => ShowWork();
            ThisPc.ToolTip = string.Format(Words.Get("Show all of {0}"), Words.Get("This PC"));
            // a notice waits while the pointer is on it, then goes a few seconds after it leaves
            ToastHost.MouseEnter += (s, e) => _toastTimer.Stop();
            ToastHost.MouseLeave += (s, e) =>
            {
                if (ToastHost.Visibility != Visibility.Visible) return;
                _toastTimer.Interval = TimeSpan.FromSeconds(4);
                _toastTimer.Start();
            };
            void ToastGone()
            {
                ToastHost.Visibility = Visibility.Collapsed;
                _toastAct = null;   // (an Undo holds the list it would bring back)
            }
            _toastTimer.Tick += (s, e) =>
            {
                _toastTimer.Stop();
                if (!Settings.Current.Animations)
                {
                    ToastHost.BeginAnimation(OpacityProperty, null);
                    ToastGone();
                    return;
                }
                // fade out rather than vanish; a toast that arrived in the meantime keeps the card on screen
                var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(Settings.Current.Moves(260)));
                fade.Completed += (s2, e2) => { if (!_toastTimer.IsEnabled) ToastGone(); };
                ToastHost.BeginAnimation(OpacityProperty, fade);
            };
            Theme.Changed += Recolor;   // Windows switched between light and dark while the app follows it
            // an undo made anywhere: the Rename page, if it is open, follows the names it gave back (through here, so
            // a page let go of is not kept alive by the event)
            Core.Organize.OrganizeRun.Undone += (log, items) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_views.TryGetValue("rename", out var page) && page is RenameView rename) rename.FollowUndo(log, items);
            }));
            AppState.I.TreeChanged += UpdateStatus;
            AppState.I.DataChanged += UpdateStatus;
            if (string.IsNullOrEmpty(_startupScan) || Settings.Disabled) AppState.I.LoadAppsAsync();
            else Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(AppState.I.LoadAppsAsync));
            ApplyMemoryUse();
            ShowAccessStatus(Elevation.IsAdministrator);
            Core.ErrorLog.Added += ErrorAdded;
            ShowNewErrors();
            UpdateStatus();
            ApplySimple();
            ApplySidebarColors();
            ButtonMenu.Under(WorkMode, WorkMenu);
            ApplyWorkMode();
            ApplyTaskAnimation();
            // A requested scan goes straight to Explore. Overview discovers drives when opened.
            if (explorerItem != null) ShowView("explore");
            else if ((!Settings.Disabled && !string.IsNullOrEmpty(_startupScan))) _current = "home";
            else ShowFirstPage();
        }

        // The screenshot and timing modes (MainWindow.TestModes.cs) are only in the developer copy that
        // build.ps1 -Tests makes; in the app the calls to these compile to nothing.
        partial void PrepareTestWindow(ref bool timingTest);
        partial void RunTestMode(string scan, ref Task<bool> handled);

        IntPtr WindowsNotification(IntPtr hwnd, int message, IntPtr change, IntPtr data, ref bool handled)
        {
            if (message == 0xA1) CloseStart();   // (WM_NCLBUTTONDOWN: the title row, where Windows moves the window, sends no click)
            // Top-level windows receive volume arrivals and removals. Several partitions can arrive together.
            if (message == 0x219 && (change.ToInt64() == 0x8000 || change.ToInt64() == 0x8004) &&
                data != IntPtr.Zero && System.Runtime.InteropServices.Marshal.ReadInt32(data, 4) == 2 && !_driveUpdateQueued)
            {
                _driveUpdateQueued = true;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _driveUpdateQueued = false;
                    if (IsClosed) return;
                    if (ViewHost.Content is HomeView home && home.IsVisible) home.DrivesChanged();
                    if (_views.TryGetValue("drives", out var page)) ((DrivesView)page).DrivesChanged();
                    Pins.DrivesChanged();
                    DriveWatch.Tell();
                }));
            }
            // The regional format was changed in Windows, which says so several times.
            else if (message == 0x1A && data != IntPtr.Zero && !_regionQueued &&
                System.Runtime.InteropServices.Marshal.PtrToStringUni(data) == "intl")
            {
                _regionQueued = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    _regionQueued = false;
                    if (!IsClosed && Core.Region.FollowWindows()) FormatsChanged();
                }));
            }
            return IntPtr.Zero;
        }

        bool _driveUpdateQueued, _regionQueued;

        string Arg(string name) => Arg(_args, name);

        static string Arg(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return i + 1 < args.Length ? args[i + 1] : "";
            return null;
        }

        internal static string ScanArgument(string[] args)
        {
            string scan = Arg(args, "--scan");
            // Explorer appends \. to protect a drive's trailing slash inside quotes. Resolve it
            // before looking up the requested folder in a whole-drive index.
            if (scan != null) return scan.EndsWith(@"\.", StringComparison.Ordinal) && !ScanSet.IsSet(scan)
                ? ShellIntegration.TransferPath(scan, destination: true) ?? scan : scan;
            // A folder on its own: an older Explorer command or a shortcut, after any
            // switches that take no value, so "--no-elevate D:\Photos" scans it too
            int first = 0;
            while (first < args.Length && Array.Exists(PlainSwitches, s => string.Equals(s, args[first], StringComparison.OrdinalIgnoreCase))) first++;
            string folderArg = first < args.Length && !args[first].StartsWith("--") ? ShellIntegration.NormalizeArg(args[first]) : null;
            return Wsl.ReadOnly(folderArg) || Directory.Exists(folderArg) ? folderArg : null;
        }

        async void OnLoaded(object sender, RoutedEventArgs e)
        {
            string scan = _startupScan;
            Task<bool> testMode = null;
            RunTestMode(scan, ref testMode);
            if (testMode != null && await testMode) return;
            else if (_explorerItem != null) await OpenExplorerItem(_explorerItem);
            else if (Arg("--recover-locations") is string locations && locations.Length > 0)
            {
                GetView<RecoverView>("recover").InitialLocations = ScanSet.Canonical(locations);
                ShowView("recover");
            }
            else if (!string.IsNullOrEmpty(scan))
            {
                if (Opening == null) StartScan(scan);
                else
                {
                    var opening = Opening;
                    Opening = null;
                    opening.FirstLayout ??= opening.Scan.Status == TaskStatus.RanToCompletion
                        ? ShowFinishedScan(opening) : StartScanAsync(scan, run: opening);
                }
                if (ViewHost.Content == null && !IsClosed) ShowView("home");
            }
            else if (!Settings.Disabled && Settings.Current.ReopenLastScan && App.OneMore == null)
            {
                await OpenLastScanAtStartup();
                if (AppState.I.Tree == null) _ = OfferScanAtStart(null);
            }
            else (ViewHost.Content as HomeView)?.LoadInitialDrives();
            StartWarmUp();   // (a saved scan started it once it was drawn)
            WatchForUpdates();
            // A previous preference alone cannot create or move the Windows sign-in command.
#if TESTS
            if (BackgroundTasks.SkipStartupRegistration) return;
#endif
            if (!Settings.Disabled && Settings.Current.FollowChanges)
                await Task.Run(JournalFollower.ResumeIfRegistered);
        }

        /// <summary>A folder or drive chosen in File Explorer while the window is open.  A folder of a scan at work, or of one that
        /// Windows' record of changes brings up to date, is shown at once.  Any other place is scanned.</summary>
        internal async Task OpenExplorerFolder(string path)
        {
            path = ScanSet.Canonical(path);
            bool inside = AvailableTree("explore", path) is { } held && QuickToUpdate(held) && !string.Equals(held.Target, path, StringComparison.OrdinalIgnoreCase);
            if (!inside && ActiveScan == null)
            {
                StartScan(path);
                return;
            }
            await OpenLocations("explore", path);
            var shown = AppState.I.Tree;
            if (IsClosed || shown == null || shown.LiveSession != null) return;
            if (!inside || IsBusy)
            {
                RefreshAfterFileChanges(new[] { path });   // (an older scan has it: brought up to date once the scan at work is done)
                return;
            }
            if (!await RefreshAsync(quiet: true) && ReferenceEquals(AppState.I.Tree, shown)) StartScan(path);
        }

        internal async Task OpenExplorerItem(string path)
        {
            if (Wsl.ReadOnly(path) && WslSessions.Current is { } sessions)
            {
                string issue = Wsl.TryParse(path, out string distro, out _) ?
                    await sessions.OpenSession(distro, start: false) : WslSessions.CannotOpen;
                if (IsClosed) return;
                if (issue != null) { Toast(string.Format(Words.Get(issue), distro ?? path)); return; }
            }
            bool folder = await Task.Run(() => Directory.Exists(path));
            string parent = folder ? path : FileTree.Above(path);
            if (IsClosed || string.IsNullOrEmpty(parent)) return;
            var opening = OpenLocations("explore", parent);
            int request = _locationRequest;
            await opening;
            var state = AppState.I;
            if (folder) return;
            bool InParent() => !IsClosed && request == _locationRequest && _current == "explore" && state.Tree != null &&
                state.Tree.FindByPath(parent) == state.Folder;
            if (!InParent()) return;
            bool SelectFile()
            {
                int node = state.Tree.FindByPath(path);
                if (node < 0 || !state.Tree.IsAlive(node)) return false;
                state.Select(node);
                return true;
            }
            bool selected = SelectFile();
            var finished = _foregroundFinished?.Task;
            if (selected && finished == null) return;
            int navigation = state.NavigationVersion;
            bool StillWanted() => navigation == state.NavigationVersion && InParent() &&
                (state.Selected == state.Folder || state.Selected == state.Tree.FindByPath(path));
            // Explorer may have just pasted this file into an already indexed folder.
            async Task<bool> Exists() => !IgnoredPaths.Current.Hides(path) && await Task.Run(() => WslSessions.CanRead(path) && File.Exists(path));
            void Missing() => Toast(Words.Get("File not found") + "  " + path, kind: NoteKind.Problem);
            if (!selected && !await Exists())
            {
                if (StillWanted()) Missing();
                return;
            }
            if (!StillWanted()) return;
            if (finished != null)
            {
                if (!selected && !finished.IsCompleted && ActiveScan?.For(parent) != null && !SelectFile())
                {
                    await Task.WhenAny(RequestLiveFolder(parent, refresh: true), finished);
                    if (!StillWanted()) return;
                    SelectFile();
                }
                // The final index can predate the live listing. Resolve the path again unless
                // the scan stopped or the user chose another item in the meantime.
                if (!await finished || !StillWanted() || SelectFile() || !await Exists()) return;
            }
            if (_quietUpdate) await _quietFinished;
            if (!StillWanted() || IsBusy || SelectFile()) return;
            if (!Settings.Current.JournalRefresh || !await RefreshAsync())
            {
                if (!StillWanted() || IsBusy) return;
                await StartScanAsync(parent, restoreFolder: parent, forceFull: true, resultView: "explore");
                if (!InParent() || state.Selected != state.Folder) return;
            }
            else if (!StillWanted()) return;
            if (!SelectFile()) Missing();
        }

        // ------------------------------------------------------------------ keyboard shortcuts

        /// <summary>Enter does what the page's main button says, unless what has the keyboard has a use for it.</summary>
        bool EnterIsForPage(object at) => InUse switch
        {
            CopyView copy => copy.Picked.TakesEnter(at),
            DeleteFilesView delete => delete.Picked.TakesEnter(at),
            _ => at is not (System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.Primitives.Selector or MenuItem or TextBox { AcceptsReturn: true } or SearchBox { Leads: true })
        };

        // ------------------------------------------------------------------ navigation

        readonly Dictionary<string, RadioButton> _navMap = new Dictionary<string, RadioButton>();

        void EnsureNavMap()
        {
            if (_navMap.Count > 0) return;
            _navMap["home"] = NavHome;
            _navMap["explore"] = NavExplore;
            _navMap["rename"] = NavRename;
            _navMap["files"] = NavFiles;
            _navMap["types"] = NavTypes;
            _navMap["apps"] = NavApps;
            _navMap["dupes"] = NavDupes;
            _navMap["delete"] = NavDelete;
            _navMap["copy"] = NavCopy;
            _navMap["commander"] = NavCommander;
            _navMap["clean"] = NavClean;
            _navMap["recover"] = NavRecover;
            _navMap["changes"] = NavChanges;
            _navMap["drives"] = NavDrives;
            _navMap["about"] = NavAbout;
            _navMap["settings"] = NavSettings;
            _navMap["log"] = NavLog;
            _navMap["scans"] = NavScans;
            _navMap["errors"] = NavErrors;
            _navMap["notifications"] = NavNotifications;
        }

        // Compare has a window and tasks of its own, which the tab it is opened from counts.
        static string TabOf(string page) => page == CompareView.Page ? "commander" : page;

        string NameOf(string page) => page == CompareView.Page ? Words.Get("Compare 2 folders") : (string)_navMap[page].Content;

        internal void ApplySidebarColors()
        {
            Application.Current.Resources["TabIcons"] = Settings.Current.TabIcons ? Visibility.Visible : Visibility.Collapsed;
            Application.Current.Resources["TabDot"] = Settings.Current.TabIcons ? V.Space(20, 9, 0, 0) : V.Space(3, 10, 0, 0);
            FitOwnTabs();
            // Use the palette's contrast-adjusted inks, including when Windows changes the theme.
            foreach (var entry in _navMap)
            {
                if (Settings.Current.SidebarIcons == SidebarColors.Neutral)
                {
                    entry.Value.ClearValue(Control.BackgroundProperty);
                    continue;
                }
                string ink = Settings.Current.SidebarIcons == SidebarColors.Accent ? "AccentHover" : entry.Key switch
                {
                    "home" or "rename" or "about" => "ItemInkDocuments",
                    "explore" or "copy" or "commander" or "drives" => "ItemInkCode",
                    "clean" => "ItemInkArchives",
                    "files" or "dupes" => "ItemInkAudio",
                    "types" or "apps" => "ItemInkImages",
                    "changes" or "recover" => "ItemInkData",
                    "delete" => "ItemInkVideo",
                    _ => "ItemInkSystem"
                };
                entry.Value.SetResourceReference(Control.BackgroundProperty, ink);
            }
        }

        void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (_navSuppress || ViewHost == null) return; // fires during InitializeComponent for IsChecked="True"
            EnsureNavMap();
            foreach (var kv in _navMap)
                if (ReferenceEquals(kv.Value, sender)) { ShowView(kv.Key); break; }
        }

        // ------------------------------------------------------------------ the simple view

        /// <summary>The tools of the simple view, which are what the app is for: seeing what fills the disk, finding
        /// any file there, and giving files new names.</summary>
        static readonly string[] MainTools = { "home", "explore", "rename", "settings", "about", "log", "scans", "errors", "notifications" };

        /// <summary>Tools opened another way while the list is short (Ctrl+F, a button on a page): each stays in the
        /// list from then on, so the page on screen is never one the list does not name.</summary>
        readonly HashSet<string> _opened = new HashSet<string>();

        /// <summary>
        /// Shows the short list of tools or all of them, as the settings say (<see cref="Settings.Simple"/>), and has
        /// the pages that leave things out in the simple view follow.  Nothing is switched off by it: every tool is
        /// one click on "More tools" away, and whatever a page links to still opens.
        /// </summary>
        public void ApplySimple()
        {
            EnsureNavMap();
            bool simple = Settings.Current.Simple;
            foreach (var kv in _navMap) ListPage(kv.Key);
            NavMore.Content = simple ? Words.Get("More tools") : Words.Get("Fewer tools");
            NavMore.Tag = FindResource(simple ? "IcChevronDown" : "IcChevronUp");
            Tabs.InvalidateMeasure();
            NavMore.ToolTip = simple ? Words.Get("Show all tools and the chart controls of Disk usage")
                                     : Words.Get("Show only the main tools: Overview, Disk usage and Rename");
            if (_views.TryGetValue("explore", out var explore)) (explore as ExploreView)?.ApplySimple();
            if (_views.TryGetValue("home", out var home)) (home as HomeView)?.Refresh();
        }

        /// <summary>Whether the short list leaves this page out.  (In the title row a page it does list can still wait in the menu
        /// there, <see cref="PageTabs"/>: hidden then, not collapsed.)</summary>
        void ListPage(string key)
        {
            var page = _navMap[key];
            bool listed = !Settings.Current.Simple || Loading.GetPending(page) > 0 || key == TabOf(_current) || _opened.Contains(key) ||
                Array.IndexOf(MainTools, key) >= 0;
            if (listed == (page.Visibility != Visibility.Collapsed)) return;
            page.Visibility = listed ? Visibility.Visible : Visibility.Collapsed;
        }

        internal void SetSimple(bool simple)
        {
            Settings.Current.Simple = simple;
            Settings.Current.Save();
            _opened.Clear();
            ApplySimple();
        }

        /// <summary>"More tools" / "Fewer tools" was chosen - by a click, a key, or a screen reader selecting it (which
        /// marks it without clicking: hence Checked, not Click).</summary>
        void More_Checked(object sender, RoutedEventArgs e)
        {
            NavMore.IsChecked = false;   // a switch, not a page: it never stays marked
            SetSimple(!Settings.Current.Simple);
        }

        // In a short window the list scrolls. Show the selection after the sidebar has been laid out.
        void RevealNavItem(RadioButton item) =>
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (item.IsVisible) item.BringIntoView(); }));

        public void ShowView(string key) => ShowView(key, rememberPane: true);

        void ShowView(string key, bool rememberPane)
        {
            RestLater();
            if (key == "search")   // it is a part of Explore
            {
                ShowView("explore", rememberPane);
                FocusSearch();
                return;
            }
            EnsureNavMap();
            if (key == CompareView.Page)   // it has a window of its own
            {
                CompareWindow.Open?.Front();
                return;
            }
            if (IsSheet(key))
            {
                OpenSheet(key);
                return;
            }
            if (_navMap.TryGetValue(key, out var rb) && rb.Visibility == Visibility.Collapsed)
            {
                _opened.Add(key);   // a tool the short list leaves out, opened another way: it joins the list
                rb.Visibility = Visibility.Visible;
            }
            if (rb != null && rb.IsChecked != true)
            {
                _navSuppress = true;
                rb.IsChecked = true;
                _navSuppress = false;
            }
            if (rb != null) RevealNavItem(rb);
            LowerSheet();
            // another page opens while Explore's chart has the whole window: the window is itself again
            if (key != "explore" && _chartRoom != ChartRoom.Page && _views.TryGetValue("explore", out var chartPage)) (chartPage as ExploreView)?.LeaveFull();
            var view = GetView(key);
            if (!ReferenceEquals(ViewHost.Content, view))
            {
                if (Arranging) SetArranging(false);
                ShowGuide(null);   // (it was for the page that is left)
                ViewHost.Content = view;
                PagePurpose.Text = view is CommanderView files ? files.PanelHint : rb == NavSettings || rb == NavAbout ? null : rb?.ToolTip as string;
                if (Settings.Current.Animations)
                {
                    view.Opacity = 0;
                    // brief: the page can be read and used at once, the fade only softens the change
                    view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Settings.Current.Moves(80))));
                }
                else
                {
                    view.BeginAnimation(OpacityProperty, null);   // a fade still under way ends at once
                    view.Opacity = 1;   // a page faded in before keeps 0 under its finished fade
                }
            }
            string left = _current;
            if (rememberPane && left != key) AppState.I.Leave();
            AppState.I.Page = _current = key;
            PlaceScanOffer();
            if (App.OneMore == null && Array.IndexOf(Pages, key) >= 0) Settings.Current.LastPage = key;
            ShowCurrentCard();
            if (left != key) LeaveTasks();
            ShowTasks();
            if (left != key || key == "explore") UpdateStatus();
            (view as IActivatable)?.Activated();
            WarmUp.Behind(view);
            UpdateNavigation();
            // files renamed on the Rename page: the scan follows once the page is left, so the others show the new names
            if (left == "rename" && key != "rename" && _views.TryGetValue("rename", out var rename)) (rename as RenameView)?.Left();
        }

        // Keep the page's real picker (including its actions, accessible label and enabled state) in one place.
        void ViewLocationChanged(object sender, EventArgs e)
        {
            var view = ViewHost.Content;
            FrameworkElement picker = view switch
            {
                ExploreView page => page.Locations,
                LargestFilesView page => page.Locations,
                FileTypesView page => page.LocationControl,
                GrowthView page => page.Locations,
                _ => null
            };
            if (picker?.Parent is Panel panel) panel.Children.Remove(picker);
            if (picker != null)
            {
                picker.Margin = new Thickness(0);
                if (picker is LocationButton button)
                {
                    button.UseInHeader();
                    button.Named = FitPlace;   // a page may choose its place only after it is shown
                }
            }
            PageLocation.Content = picker;
            PlaceExplorePath();
            ScopeBand.Visibility = picker == null ? Visibility.Collapsed : Visibility.Visible;
            var bar = (view as IPageBar)?.Bar;
            PageStart.Content = bar?.Start;
            CloseStart();
            FollowTop(bar?.Top);
            BrowseFolderChanged();
        }

        int _statusOf = -1;   // the folder the status line speaks of

        void BrowseFolderChanged()
        {
            if (_statusOf != StatusScope(AppState.I.Tree)) UpdateStatus();
            UpdateBrowseLocation();
            if (ViewHost.Content is GrowthView growth) growth.UpdateLocation();
            else if (ViewHost.Content is LargestFilesView or FileTypesView) ((IActivatable)ViewHost.Content).Activated();
            UpdateNavigation();
        }

        void UpdateBrowseLocation()
        {
            FitPlace();
            NameFind();
        }

        /// <summary>The row under the title in the width there is: a long way to the folder gives up its middle, then the way back to
        /// This PC goes, before the page's own buttons lose their room.</summary>
        const double Between = 25, LeastPlace = 124;   // what stands between the parts of the row; the least that still tells where the page looks

        void FitPlace()
        {
            double rest = PaneHeader.ActualWidth - LocationNav.ActualWidth - Between, all = OfferAll();
            PickTransfer.MaxWidth = Math.Max(110, Math.Min(380, rest - PageStart.ActualWidth));
            double place = ScopeBand.IsVisible ? 210 + all : 0;
            if (rest > 0) StartArea.MaxWidth = Math.Max(LeastPlace, rest - place);
            double room = rest - StartArea.ActualWidth;
            if (room > 0) ScopeBand.MaxWidth = Math.Max(120 + all, room);
            room = Math.Max(1, room - all);
            if (ThisPc.IsVisible) _wayToPc = ThisPc.DesiredSize.Width + 24;   // (with the arrow after it)
            if (room > 0 && PageLocation.Content is LocationButton shown) shown.Fit(room - _wayToPc - ((ScopeTrail.Content as OneLine)?.Whole ?? 0));
            bool roomy = room <= 0 || room >= _wayToPc + PageLocation.DesiredSize.Width + Math.Min(150, ScopeTrail.DesiredSize.Width);
            ThisPc.Visibility = PageUnder != "home" && roomy && PageLocation.Content is not LocationButton { NamesThisPc: true } ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>While the page shows a drive or a folder of the place alone, a button beside the path leads back to all of it.  Its width.</summary>
        double OfferAll()
        {
            string whole = (PageLocation.Content as LocationButton)?.Whole;
            ShowAll.Visibility = whole != null ? Visibility.Visible : Visibility.Collapsed;
            if (whole == null) return 0;
            ShowAllText.Text = string.Format(Words.Get("Show all of {0}"), whole);
            System.Windows.Automation.AutomationProperties.SetName(ShowAll, ShowAllText.Text);
            ShowAll.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            ShowAll.ToolTip = ShowAllText.DesiredSize.Width >= ShowAllText.MaxWidth ? ShowAllText.Text : null;   // (a long name is cut)
            return ShowAll.DesiredSize.Width;
        }

        void ShowAll_Click(object sender, RoutedEventArgs e) => (PageLocation.Content as LocationButton)?.ShowWhole();

        double _wayToPc = 90;

        void PlaceRow_SizeChanged(object sender, SizeChangedEventArgs e) => FitPlace();

        /// <summary>All drives on the page one is on, as This PC in the menu of the place: a click in the path never leaves the page.</summary>
        void ThisPc_Click(object sender, RoutedEventArgs e) => OpenThisPc(PageUnder);

        void PlaceExplorePath()
        {
            var view = ViewHost.Content;
            ShowBands();
            ScopeTrail.Content = (PageLocation.Content as LocationButton)?.Trail;
            if (NavTools.Parent is Panel old) old.Children.Remove(NavTools);
            if (_chartRoom == ChartRoom.Page) LocationNav.Child = NavTools;
            if (!(view is ExploreView explore)) return;
            // Enlarged charts keep navigation and measurement controls in their own toolbar.
            UIElement measures = explore.Measures;
            if (_chartRoom != ChartRoom.Page)
            {
                LocationNav.Child = null;
                explore.MeasureHost.Content = null;
                explore.ControlsLeft.Children.Insert(0, NavTools);
                if (!explore.ControlsLeft.Children.Contains(measures)) explore.ControlsLeft.Children.Add(measures);
            }
            else
            {
                explore.ControlsLeft.Children.Remove(measures);
                explore.MeasureHost.Content = measures;
            }
        }

        /// <summary>Opens the log on one kind of entry, whatever it was filtered by before.</summary>
        internal void ShowLog(string log, int kind)
        {
            ShowView(log);
            GetView<LogView>(log).ShowOnly(kind);
        }

        internal async void ReviewDeletion(FileTree tree, IList<int> nodes)
        {
            if (!ReferenceEquals(tree, AppState.I.Tree)) { Toast(Words.Get("The scan changed. Select the files again.")); return; }
            var list = DeletionForSelection();
            ShowView("delete");
            await list.AddSelection(tree, nodes);
        }

        /// <summary>Opens Copy / Move with these items of the open scan added to its list.</summary>
        internal void AddToCopy(FileTree tree, IList<int> nodes, bool? move = null)
        {
            if (!ReferenceEquals(tree, AppState.I.Tree)) { Toast(Words.Get("The scan changed. Select the files again.")); return; }
            var list = TransferForSelection();
            ShowView("copy");
            if (move != null) list.Move(move.Value);
            list.AddSelection(tree, nodes);
        }

        internal void MoveFiles(FileTree tree, IList<int> nodes)
        {
            tree = tree?.Source;
            if (tree == null || tree != AppState.I.Tree) { Toast(Words.Get("The scan changed. Select the files again.")); return; }
            if (nodes.Count > 0 && TransferForSelection().OpenMove(tree, nodes)) ShowView("copy");
        }

        /// <summary>The same for files told by their paths: from the scan on show where it has them all.</summary>
        internal async void MoveFiles(string[] files)
        {
            if (FileStorageMenu.Scanned(files, out var nodes) is { } tree)
            {
                MoveFiles(tree, nodes);
                return;
            }
            var list = TransferForSelection();
            ShowView("copy");
            list.Move(true);
            await list.AddPaths(files);
        }

        /// <summary>Opens Copy / Move on the files of a folder, to sort them into subfolders; asks which when none is given.</summary>
        internal async void SortFolder(string folder)
        {
            folder ??= await ScanSetDialog.AskAsync(this, null, LocationUse.Organize);
            if (string.IsNullOrEmpty(folder)) return;
            var list = TransferForSelection();
            ShowView("copy");
            list.SortFolder(folder);
        }

        /// <summary>Opens the Rename page on these files added to the preview from Search, Largest files or Explore.</summary>
        public void RenameFiles(IList<string> files)
        {
            ShowView("rename");
            GetView<RenameView>("rename")?.Take(files);
        }

        public void RenameFiles(FileTree tree, IList<int> files)
        {
            tree = tree?.Source;   // from Explore's filtered view: the same entries in the scan
            if (tree == null || tree != AppState.I.Tree) return;
            if (files.Count == 1 && tree.IsDir(files[0]))
            {
                RenameFolder(tree.GetPath(files[0]));
                return;
            }
            // Take includes the usual refresh on entry. Start it before Activated can queue a separate read.
            GetView<RenameView>("rename")?.Take(tree, files);
            ShowView("rename");
        }

        /// <summary>Opens Rename and asks what to add from a folder.</summary>
        /// <param name="inside">Its files are chosen already, not the folder itself.</param>
        internal void RenameFolder(string folder, bool inside = false)
        {
            ShowView("rename");
            GetView<RenameView>("rename").AddItems(folder, inside);
        }

        // The log and the original page can both undo a run. Update only the result still showing that journal.
        internal async Task FollowMoveUndo(string journal, IEnumerable<string> restored)
        {
            foreach (var page in _transfers.ToArray()) await page.FollowUndo(journal, restored);
        }

        internal void BinEmptied(string silent)
        {
            if (_views.TryGetValue("dupes", out var page) && page is DuplicatesView duplicates)
                duplicates.BinEmptied(silent);
        }

        internal async Task FollowRecycleUndo(string file, IEnumerable<string> restored, bool fromDuplicates)
        {
            foreach (var previous in _deletions.ToArray()) await previous.FollowUndo(file, restored);
            if (_views.TryGetValue("delete", out var page) && page is DeleteFilesView delete && !_deletions.Contains(delete))
                await delete.FollowUndo(file, restored);
            if (_views.TryGetValue("dupes", out page) && page is DuplicatesView duplicates)
                await duplicates.FollowUndo(file, fromDuplicates);
        }

        public T GetView<T>(string key) where T : FrameworkElement => GetView(key) as T;

        /// <summary>
        /// Builds every page again (after the theme changed: pages built in code took a copy of the old colours).
        /// What the pages show - the scan, the folder, the selection - lives in AppState and stays.
        /// </summary>
        /// <summary>
        /// The theme changed: every page takes the new colours where it is.  Nothing is built again, so no page loses
        /// its place, its scroll position or what it was showing.  The shared brushes change colour by themselves
        /// (Theme.Apply); the charts, which draw themselves, draw again; pages that picked palette colours of their own
        /// pick them again (IThemeAware).
        /// </summary>
        public void Recolor()
        {
            Redraw(this);
            ApplyEdge();
            foreach (var v in _views.Values)
            {
                if (v.Parent == null || v is CompareView) Redraw(v);   // the pages not on screen (the one on screen was drawn again above), and what has its own window
                (v as IThemeAware)?.ThemeChanged();
            }
            UpdateStatus();
        }

        /// <summary>Dates, times and numbers are written another way from now on.  The charts and the page on screen say it at
        /// once, the other pages when they are opened (they compare <see cref="Format.SizeFormatKey"/>).</summary>
        internal void FormatsChanged()
        {
            Recolor();
            AppState.I.NotifyDataChanged();
            (GetView(_current) as IActivatable)?.Activated();
        }

        /// <summary>The bars and the marks of files changed: the lists of every page draw them again.</summary>
        internal void RedrawRows()
        {
            foreach (var view in _views.Values) ShareBars.Repaint(view);
            if (_views.TryGetValue("explore", out var explore)) ((ExploreView)explore).BarsMoved();
        }

        /// <summary>Lists show in another way which folder an item is in.</summary>
        internal void LevelsChanged()
        {
            foreach (var view in _views.Values)
                foreach (var list in V.All<ListView>(view))
                    if (FolderLines.Of(list) != null) list.Items.Refresh();
        }

        /// <summary>Every chart and other self-drawn control below <paramref name="root"/> draws again.</summary>
        static void Redraw(DependencyObject root)
        {
            if (root is IFolderChart chart) chart.Refresh();   // laid out again: its colours come from the palette
            else if (root is FrameworkElement fe && fe.GetType().Namespace == typeof(IFolderChart).Namespace) fe.InvalidateVisual();
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++) Redraw(VisualTreeHelper.GetChild(root, i));
        }

        /// <summary>Makes every page anew (the window went to the notification area and lets go of them).</summary>
        public void RebuildViews()
        {
            CompareWindow.Open?.Close();
            string sheet = _sheet != null ? _current : null, current = string.IsNullOrEmpty(PageUnder) ? "home" : PageUnder;
            foreach (var v in _views.Values)
            {
                Loading.Observe(v, null);
                (v as IDetachable)?.Detach();
            }
            ClearTransfers();
            _views.Clear();
            ViewHost.Content = null;
            ShowView(current);
            if (sheet != null) ShowView(sheet);
            UpdateStatus();
        }

        FrameworkElement GetView(string key)
        {
            if (_views.TryGetValue(key, out var v)) return v;
            switch (key)
            {
                case "home": v = new HomeView(this); break;
                case "explore": v = new ExploreView(); break;
                default: v = ViewFactory.Create(key, this); break;
            }
            _views[key] = v;
            if (v is IPageMenu page && (v as IPageBar)?.Bar.Top is { } top) top.Page = page;
            Loading.Observe(v, (load, started) => PageLoadChanged(key, load, started));
            return v;
        }

        /// <summary>Opens the File types page on one folder: "what kinds of files fill this?".</summary>
        public void ShowFileTypesIn(int node) => ShowIn(node, "types");

        /// <summary>Opens the Largest files page on one folder: the quick way to "what is big in here?".</summary>
        public void ShowLargestFilesIn(int node) => ShowIn(node, "files");

        void ShowIn(int node, string page)
        {
            AppState.I.Open(node);
            ShowView(page);
        }

        /// <summary>The same page with only the files of one ending.</summary>
        internal void ShowFilesEnding(int folder, string ending)
        {
            ShowLargestFilesIn(folder);
            GetView<LargestFilesView>("files").ShowExtension(ending);
        }

        /// <summary>The same for a folder told by its path; one that no scan has is scanned.</summary>
        internal async void ShowFilesEnding(string folder, string ending)
        {
            await OpenLocations("files", folder);
            if (!IsClosed && _current == "files") GetView<LargestFilesView>("files").ShowExtension(ending);
        }

        internal void ShowOnlyFolder(int node)
        {
            AppState.I.Open(node);
            if (_current is "files" or "types" or "changes") return;
            ShowInFolders();
            GetView<ExploreView>("explore").ExpandCurrentFolder();
        }

        internal void AddToRecover(params string[] folders)
        {
            ShowView("recover");
            GetView<RecoverView>("recover").ChooseLocations(folders);
        }

        public void ShowDuplicatesFor(int node)
        {
            ShowView("dupes");
            GetView<DuplicatesView>("dupes").SetFolder(node, add: true);
        }
    }
}
