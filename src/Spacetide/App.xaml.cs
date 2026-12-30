using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Spacetide.Cli;

namespace Spacetide
{
    public partial class App : Application
    {
        public static string DataDir
        {
            get
            {
                string d = Core.AppData.Dir;
                try { if (!Directory.Exists(d) && !Core.AppData.IsHeld(d)) Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        /// <summary>True for screenshot / benchmark runs: never block on message boxes.</summary>
        public static bool Unattended;
        /// <summary>One more window, opened from the first at this folder (empty: This PC).  The icon, scheduled scans and what is
        /// remembered of the window are the first one's.</summary>
        internal static string OneMore;

        /// <summary>The window (or, started with Windows, the icon) is up: an error from then on is one to keep running
        /// after.  One before it has nothing to keep running, and ends the start.</summary>
        static bool _started;
        SingleInstance _instance;

        /// <summary>The app, ready to run. The File Explorer paste listener makes one only for its first question.</summary>
        internal static App Create()
        {
#if HOSTED_DESKTOP
            // A native entry point has no entry assembly to find the resources in.
            ResourceAssembly = typeof(App).Assembly;
#endif
            var app = new App();
            app.InitializeComponent();
            return app;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Button), UIElement.PreviewMouseLeftButtonDownEvent,
                new System.Windows.Input.MouseButtonEventHandler(UI.Views.V.OneButtonAClick));
            Core.Elevation.TakeData(e.Args);
            // Unattended checks must receive an I/O error if media disappears, even on an empty card reader.
            Core.Native.SetErrorMode(Core.Native.GetErrorMode() | Core.Native.SEM_FAILCRITICALERRORS);
            Unattended = Array.Exists(e.Args, a => string.Equals(a, "--render", StringComparison.OrdinalIgnoreCase) ||
                                                   string.Equals(a, "--render-all", StringComparison.OrdinalIgnoreCase) ||
                                                   string.Equals(a, "--offscreen", StringComparison.OrdinalIgnoreCase));
            InstallCrashHandlers();
            // (once for the program: the look is applied again whenever Windows turns light or dark)
            EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ContextMenu),
                System.Windows.Controls.ContextMenu.OpenedEvent, new RoutedEventHandler(UI.Controls.MenuPopup.PointerMenu));
            EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ContextMenu), UIElement.PreviewKeyDownEvent,
                new System.Windows.Input.KeyEventHandler(UI.ButtonMenu.ToItsEnds));
            UI.Controls.Tips.Prepare();
            UI.Controls.ClickAway.Prepare();
            UI.Controls.TabOrder.Prepare();
#if TESTS
            int walk = Array.IndexOf(e.Args, "--walk");
            if (walk >= 0) Cli.Walk.Begin(e.Args[walk + 1]);
            else if (Unattended && !Array.Exists(e.Args, a => a is "--input-test" or "--cover-test")) Cli.Walk.LeaveAlone();
#endif

            // The File Explorer paste listener started without WPF (Program, Hosted) and made this app for its first
            // question: it needs the look and these handlers only.
            if (UI.ExplorerPaste.Listens(e.Args)) return;

            if (e.Args.Length > 0 && e.Args[0] == Core.ShellIntegration.BinArg && !Core.ShellIntegration.ReviewBin(e.Args))
            {
                Shutdown(1);
                return;
            }

            if (e.Args.Length > 0 && e.Args[0] == UI.ExplorerMenu.Switch)
            {
                Shutdown(UI.ExplorerMenu.Host(e.Args));
                return;
            }

            bool transfer = Core.ShellIntegration.TransferRequest(Core.ShellIntegration.TakeNotes(e.Args), out _, out string source);
            if (transfer && source == null) { Shutdown(1); return; }

            if (e.Args.Length > 0 && e.Args[0] == Core.Scanning.UsnJournal.SetupSwitch)
            {
                Shutdown(e.Args.Length == 3 && e.Args[1].Length == 1
                    ? Core.Scanning.UsnJournal.CreateIfInactive(e.Args[1][0], e.Args[2]) : 87);
                return;
            }

            // Old shortcuts may still be cached by Explorer. Never open the old single-item
            // destination prompt or infer permission to move a file from one of those verbs.
            if ((transfer && !Core.ShellIntegration.IsPaste(e.Args[0])) ||
                (e.Args.Length > 0 && e.Args[0] == Core.ShellIntegration.FileArg))
            {
                if (source == null && (e.Args.Length == 2 || (e.Args.Length > 2 && Core.Elevation.Added(e.Args, 2)))) source = Core.ShellIntegration.TransferPath(e.Args[1]);
                if (source == null) { Shutdown(1); return; }
                StartDesktop(e, source);
                return;
            }

            // Keep the desktop startup path out of the Paste worker.
#if TESTS
            transfer |= Array.Exists(e.Args, a => string.Equals(a, "--transfer-test", StringComparison.OrdinalIgnoreCase));
#endif
            if (transfer)
            {
                if (!CheckRuntime()) return;
                Core.Scanning.WslSessions.Current = new Core.Scanning.WslSessions();
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                UI.WarmUp.PrepareTransfer();
                UI.Settings.Disabled = Unattended;
                try { UI.Settings.LoadForTransfer(); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is DecoderFallbackException)
                {
                    InitializeLanguage(e.Args, Unattended);
                    ShowTransferError(ex.Message);
                    return;
                }
                InitializeLanguage(e.Args, Unattended);
                void PreparePrompt() => ApplyLook(e.Args, UI.Settings.Current.PasteTheme switch
                {
                    UI.TransferTheme.Dark => UI.ThemeMode.Dark,
                    UI.TransferTheme.Light => UI.ThemeMode.Light,
                    UI.TransferTheme.App => UI.Settings.Current.Theme,
                    _ => UI.ThemeMode.System
                });

                // Explorer may already have returned the user to another application.
                // Keep the failure exit code even when the report is dismissed later.
                void ShowTransferError(string message)
                {
                    if (Unattended) { Shutdown(1); return; }
                    PreparePrompt();
                    MainWindow = new UI.TransferWindow(UI.CopyStatus.Reason(message));
                    MainWindow.Closed += (sender, args) => Shutdown(1);
                    MainWindow.Show();
                }
#if TESTS
                if (source == null)
                {
                    UI.TransferWindow.Test(e.Args, PreparePrompt);
                    return;
                }
#endif
                var paste = UI.TransferWindow.Paste(source, PreparePrompt, out string problem, Core.ShellIntegration.IsBatchPaste(e.Args[0]));
                if (paste == null)
                {
                    if (problem != null) ShowTransferError(UI.Words.Get(problem));
                    else Shutdown(0);   // a cut pasted where it already is: nothing to do
                    return;
                }
                MainWindow = paste;
                ShutdownMode = ShutdownMode.OnMainWindowClose;
                paste.ShowPaste();
                return;
            }
            StartDesktop(e);
        }

        void StartDesktop(StartupEventArgs e, string explorerItem = null)
        {
            // The background follower: no window, just a loop that reads the change journal now and then.
            if (Array.Exists(e.Args, a => string.Equals(a, "--follow", StringComparison.OrdinalIgnoreCase)))
            {
                // optional, for tests: --interval <seconds> --cycles <n>
                int interval = 20, cycles = int.MaxValue;
                for (int i = 0; i + 1 < e.Args.Length; i++)
                {
                    if (string.Equals(e.Args[i], "--interval", StringComparison.OrdinalIgnoreCase)) int.TryParse(e.Args[i + 1], out interval);
                    if (string.Equals(e.Args[i], "--cycles", StringComparison.OrdinalIgnoreCase)) int.TryParse(e.Args[i + 1], out cycles);
                }
                Shutdown(Core.Scanning.JournalFollower.Run(Math.Max(1, interval), Math.Max(1, cycles)));
                return;
            }

            if (CommandLine.IsHeadless(e.Args))
            {
                Unattended = true;
#if TESTS
                InitializeRegion(e.Args, true);
#endif
                // A command has no window, so nothing may be left of it after an error: the crash handler's message box
                // would leave it in memory unseen - and one started as administrator cannot be ended by its user then.
                int code;
                try { code = CommandLine.Run(e.Args); }
                catch (Exception ex)
                {
                    WriteCrash("a command", ex);
                    code = 3;
                }
                Shutdown(code);
                return;
            }

            bool Has(string flag) => Array.Exists(e.Args, a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));
            bool trayStart = Has("--tray");
            bool diagnostic = false;
#if TESTS
            diagnostic = Unattended || Has("--reopen-test") || Has("--scan-test") || Has("--tray-test") || Has("--schedule-test");
            UI.BackgroundTasks.SkipStartupRegistration = diagnostic;
#endif
            int more = Array.IndexOf(e.Args, "--window");
            if (more >= 0) OneMore = more + 1 < e.Args.Length && Path.IsPathRooted(e.Args[more + 1]) ? Core.ShellIntegration.TransferPath(e.Args[more + 1], destination: true) ?? e.Args[more + 1] : "";
            if (!diagnostic && OneMore == null)
            {
                _instance = new SingleInstance();
                Core.Elevation.WaitForRestart(e.Args, _instance.Claim);
                if (!_instance.StartOrActivate(e.Args, trayStart, explorerItem))
                {
                    Shutdown(0);
                    return;
                }
            }

            bool emptyBin = Core.ShellIntegration.ReviewBin(e.Args);   // a small window only, not the app's
            var windowUp = trayStart || emptyBin ? null : UI.WarmUp.PrepareWindow();
            // Every start compiles the same methods before the window can show.  The runtime notes which (a small file
            // beside the settings) and, from the second start on, compiles them ahead on the other processors while
            // this one makes the window.  Only for a start that shows the window, so no other kind of run replaces
            // the list with its own.
            if (!Unattended && !trayStart && !Core.AppData.WritesHeld)
            {
                try
                {
                    bool withPlace = explorerItem != null || Array.Exists(e.Args, a => !a.StartsWith("--", StringComparison.Ordinal));
#if TESTS
                    withPlace &= !Has("--reopen-test");
                    if (!Cli.OpeningsList.Records)
#endif
                    {
                        System.Runtime.ProfileOptimization.SetProfileRoot(DataDir);
                        System.Runtime.ProfileOptimization.StartProfile("start.jit");
                        UI.WarmUp.PrepareStart(withPlace);
                    }
                }
                catch { }
            }

            // Test / screenshot modes never touch the user's settings.
            UI.Settings.Disabled = Unattended;
            Core.Drives.SpeedHistory.Disabled = Core.Drives.HealthRecord.Disabled = UI.Settings.Disabled;
            string preferences = !diagnostic && e.Args.Length == 0 &&
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPACETIDE_DATA"))
                ? Core.AppData.FirstPreferences(AppDomain.CurrentDomain.BaseDirectory, Core.AppData.Dir) : null;
#if TESTS
            if (diagnostic && Array.IndexOf(e.Args, "--settings") is var given && given >= 0) UI.Settings.Pretend(e.Args[given + 1]);
#endif
            UI.Settings.Load();
            bool showPortableNotice = UI.Settings.Current.LoadedPortable && !UI.Settings.Current.PortableNoticeSeen;
            InitializeLanguage(e.Args, diagnostic);
            UI.Settings.Current.Apply(); // also in test modes: they must not write history
            UI.DividerSizes.Apply();
            // "Always start as administrator" in Settings (off unless switched on): ask Windows now for the rights Fast scan
            // needs.  Never in test or screenshot runs, and never for a standard account (Windows would ask that user
            // for somebody else's password at every start; they can still ask for it with the switch in the title bar).
            bool testRun = UI.Settings.Disabled || Has("--no-elevate") || Has("--reopen-test") || Has("--scan-test") || Has("--tray-test") || Has("--schedule-test");
            // --tray: started with Windows, into the notification area.  That start never asks for administrator rights
            // (no permission prompt at every sign-in); its checks use Windows' record of changes instead of Fast scan.
            if (trayStart && !UI.Settings.Current.TrayMode)
            {
                UI.BackgroundTasks.SetStartWithWindows(false);   // left over from when the icon was switched on: tidy it away
                Shutdown(0);
                return;
            }
            // (a start from File Explorer's "SpaceTide..." command too: it is a start like any other)
            if (UI.Settings.Current.AlwaysAdmin && !testRun && !trayStart && !Core.ShellIntegration.ReviewBin(e.Args) &&
                !Core.Elevation.IsAdministrator && Core.Elevation.CanElevateWithConsent)
            {
                string args = string.Join(" ", Array.ConvertAll(e.Args, UI.MainWindow.QuoteArg));
                UI.Views.SettingsView.KeepPasteNote();
                if (Core.Elevation.RelaunchElevated(args, restarting: true))
                {
                    Shutdown(0);
                    return;
                }
            }

            if (!CheckRuntime()) return;

            if (!diagnostic) Core.Scanning.WslSessions.Current = new Core.Scanning.WslSessions();
            string scan = trayStart ? null : UI.MainWindow.ScanArgument(e.Args);
            bool directScan = !Unattended && !string.IsNullOrEmpty(scan) && !Has("--recover-locations");
            if (directScan) UI.WarmUp.AwaitingInteraction = true;
            var opening = directScan && !diagnostic && !Core.ScanSet.IsSet(scan)
                ? new UI.MainWindow.OpeningScan(scan) : null;

            // Start loading the saved scan on a background thread now so disk I/O and decompression overlap with
            // theme loading, window creation and the first frame instead of waiting until MainWindow.Loaded fires.
            if (!UI.Settings.Disabled && UI.Settings.Current.ReopenLastScan && !trayStart &&
                (e.Args.Length == 0 || Has("--reopen-test") ||
                 (!Array.Exists(e.Args, a => a.StartsWith("--", StringComparison.Ordinal) && !string.Equals(a, "--no-elevate", StringComparison.OrdinalIgnoreCase)) &&
                  scan == null)))
            {
                UI.StartupPreload.Begin(UI.Settings.Current.RecentDays);
            }

            ApplyLook(e.Args);
            UI.IconThemes.Apply(UI.Settings.Current.Icons);
            if (!diagnostic && !UI.Settings.Disabled) Task.Run(() => Core.ShellIntegration.RepairIfMoved());   // the Explorer menu follows the exe when it moved

            if (trayStart)
            {
                // only the icon: no window and no scan in memory until the user opens it
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
            }
            else if (emptyBin)
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Dispatcher.BeginInvoke(new Action(EmptyBin));
                _instance?.Listen();
                _started = true;
                return;
            }
            else
            {
                // A static scan needs no additional hardware surfaces. Switch to normal WPF
                // acceleration on the first interaction for browsing and animation.
                var rendering = System.Windows.Media.RenderOptions.ProcessRenderMode;
                if (directScan) System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                var window = new UI.MainWindow(e.Args, scan, explorerItem) { Opening = opening };
                MainWindow = window;
                ShutdownMode = ShutdownMode.OnMainWindowClose;
                if (opening?.Scan.Status == TaskStatus.RanToCompletion)
                    opening.FirstLayout = window.ShowFinishedScan(opening);
                window.Show();
                windowUp.Set();
                if (!diagnostic && OneMore == null && Core.AppData.PortablePreferences != null)
                    UI.Views.SettingsView.CheckPortable(window, preferences, showPortableNotice);
                if (!diagnostic && OneMore == null)
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() =>
                    {
                        if (window.IsClosed || !window.IsVisible || window.OwnedWindows.Count > 0) return;
                        UI.Views.SettingsView.CheckPasteCopy(window);
                    }));
                if (directScan)
                {
                    // Do not hold both the scanner's temporary buffers and the hardware
                    // renderer's surfaces during startup. Interaction always takes priority.
                    void Restore(object sender, EventArgs args)
                    {
                        window.PreviewMouseDown -= Restore;
                        window.PreviewKeyDown -= Restore;
                        window.PreviewMouseWheel -= Restore;
                        window.Closed -= Restore;
                        System.Windows.Media.RenderOptions.ProcessRenderMode = rendering;
                        UI.WarmUp.AwaitingInteraction = false;
                        if (!window.IsClosed && !UI.Settings.Disabled) UI.WarmUp.Start(Dispatcher);
                    }
                    window.PreviewMouseDown += Restore;
                    window.PreviewKeyDown += Restore;
                    window.PreviewMouseWheel += Restore;
                    window.Closed += Restore;
                    // Keep start.jit confined to startup even when the result is left on screen.
                    Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                    {
                        try { System.Runtime.ProfileOptimization.StartProfile(null); } catch { }
#if TESTS
                        Cli.OpeningsList.Started();
#endif
                    }));
                }
            }
            UI.BackgroundTasks.Apply();   // the icon, the scheduled checks and the start with Windows, as the settings say
            if (OneMore == null) UI.UpdateNotice.Start(Dispatcher);   // a newer version? asked once the start is done (signed copies only)
#if TESTS
            // --offer-update [seconds]: as if the website had named a newer version, now or a while after the start, to see and use the
            // message in the running program
            int offer = Array.IndexOf(e.Args, "--offer-update");
            if (offer >= 0) OfferUpdate(offer + 1 < e.Args.Length && int.TryParse(e.Args[offer + 1], out int seconds) ? seconds : 0);
            async void OfferUpdate(int after)
            {
                await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                await System.Threading.Tasks.Task.Delay(after * 1000);
                var running = UI.UpdateNotice.Running;
                UI.UpdateNotice.DeliverForTest(new Core.UpdateCheck.Release { Version = new Version(running.Major, running.Minor + 1, 0), Page = Core.UpdateCheck.Website });
            }
#endif
            if (!diagnostic) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => UI.Settings.Current.RenewPasteLooks()));
            _instance?.Listen();
            if (OneMore != null) SingleInstance.AnswerWork(() => MainWindow is UI.MainWindow { Works: true });
            _started = true;
        }

        async void EmptyBin()
        {
            try { await UI.BinWindow.Run(null); }
            finally
            {
                // SpaceTide was opened while the small window was there: it goes on as after any other start
                if (MainWindow is UI.MainWindow { IsClosed: false })
                {
                    ShutdownMode = ShutdownMode.OnMainWindowClose;
                    UI.BackgroundTasks.Apply();
                }
                else Shutdown(0);
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                Core.Scanning.WslSessions.Current?.Dispose();
                base.OnExit(e);
                UI.Settings.Current.WaitForSave();
                UI.Labels.WaitForSave();
                UI.Views.ZipOut.Clear();
            }
            finally { _instance?.Dispose(); }
        }

        static void InitializeLanguage(string[] args, bool diagnostic)
        {
            string language = UI.Settings.Current.DisplayLanguage;
#if TESTS
            if (diagnostic)
            {
                int index = Array.IndexOf(args, "--language");
                language = index >= 0 && index + 1 < args.Length ? args[index + 1] : "en";
                if (Array.IndexOf(args, "--pseudo-words") >= 0)
                {
                    language = "de";   // any translated language: its keys are the ones every file has
                    UI.Words.Pseudo = true;
                }
            }
#endif
            UI.Words.Initialize(language);
#if TESTS
            if (diagnostic && Array.IndexOf(args, "--from-right") >= 0) Core.Region.TextsFromRight = true;
#endif
            InitializeRegion(args, diagnostic);
        }

        static void InitializeRegion(string[] args, bool diagnostic)
        {
#if TESTS
            // As the language: pictures and checks look the same on every PC unless one is named.
            if (diagnostic)
            {
                int index = Array.IndexOf(args, "--region");
                Core.Region.Use(index >= 0 && index + 1 < args.Length ? args[index + 1] : "en-US");
                return;
            }
#endif
            Core.Region.Use(UI.Settings.Current.RegionalFormat);
        }

        internal static void ApplyLook(string[] args, UI.ThemeMode? transferTheme = null)
        {
            UI.Reading.SetFont(UI.Settings.Current.Font);
            // The look: the user's choice (dark by default); test and screenshot runs are dark unless --theme says
            // otherwise, so their pictures do not depend on the PC they run on.  --look "Deep tide" names one of
            // the looks, for a picture of it (it counts for the dark or the light list, whichever has it).
            var theme = transferTheme ?? (UI.Settings.Disabled ? UI.ThemeMode.Dark : UI.Settings.Current.Theme);
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (string.Equals(args[i], "--theme", StringComparison.OrdinalIgnoreCase) && Enum.TryParse(args[i + 1], true, out UI.ThemeMode forced)) theme = forced;
                if (string.Equals(args[i], "--look", StringComparison.OrdinalIgnoreCase))
                {
                    UI.Theme.DarkName = UI.Theme.LightName = args[i + 1];
                    // in a picture, the Settings page then names the look that is on (nothing is saved in such a run)
                    if (UI.Settings.Disabled) UI.Settings.Current.DarkTheme = UI.Settings.Current.LightTheme = args[i + 1];
                }
            }
            if (UI.Settings.Disabled) UI.Settings.Current.Theme = theme;
#if TESTS
            if (UI.Settings.Disabled && Array.Exists(args, a => string.Equals(a, "--classic", StringComparison.OrdinalIgnoreCase))) UI.Settings.Current.ClassicLayout = true;
#endif
            UI.Reading.Apply(Current.Resources);
            UI.Theme.Apply(theme);
        }

        bool CheckRuntime()
        {
            if (!HasNet48())
            {
                MessageBox.Show("SpaceTide needs .NET Framework 4.8 or later.\n\nIt is built into Windows 10 (May 2019 Update and later) and Windows 11. " +
                                "On Windows 7 SP1 or 8.1, install it from Microsoft's website and reopen SpaceTide.",
                    "SpaceTide", MessageBoxButton.OK, MessageBoxImage.Warning);
                Shutdown(1);
                return false;
            }
            return true;
        }

        static bool HasNet48()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
                {
                    object rel = k?.GetValue("Release");
                    return rel is int r && r >= 528040;
                }
            }
            catch { return true; }
        }

        void InstallCrashHandlers()
        {
            // Windows signing out or shutting down closes the window for good, whatever the settings say: no question
            // about the notification area then (asked on a first close, it stood in the way of saving), no hiding.
            // (This was set only with the notification-area icon on.)
            SessionEnding += (s, ev) => UI.BackgroundTasks.Exiting = Core.ScanHistory.Closing = true;
            DispatcherUnhandledException += (s, ev) =>
            {
                WriteCrash("UI thread", ev.Exception);
                ev.Handled = true;
                // Before the window is up there is nothing to keep running: the start ends, saying why.  (It stayed in
                // memory with no window, unseen, and each new try added one.)
                if (Unattended || !_started)
                {
                    if (!Unattended) StartFailed(ev.Exception);
                    Shutdown(2);
                    return;
                }
                // One at a time: an error that comes again and again (in the drawing, say) is in the file each time and on the
                // screen once.
                if (_telling) return;
                _telling = true;
                try { TellTrouble(Trouble(ev.Exception.Message) + CrashNote()); }
                finally { _telling = false; }
            };
            AppDomain.CurrentDomain.UnhandledException += (s, ev) => WriteCrash("background thread", ev.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (s, ev) =>
            {
                WriteCrash("task", ev.Exception);
                ev.SetObserved();
            };
        }

        bool _telling;

        internal static string Trouble(string message) => UI.Words.Get("SpaceTide encountered an error and will try to keep running.") + " " +
            UI.Words.Get("What you were doing may not be finished. If anything looks wrong, close SpaceTide and open it again.") + "\n\n" + message;

        /// <summary>In the program's look; in the plain box of Windows when that is what fails.</summary>
        static void TellTrouble(string text)
        {
            try { if (UI.Dialogs.Unforeseen(UI.Words.Get("Something went wrong"), text)) return; }
            catch { }
            try { MessageBox.Show(Core.TextRuns.Boxed(text), "SpaceTide", MessageBoxButton.OK, MessageBoxImage.Error); }
            catch { }
        }

        /// <summary>Says why the start ended. An error in the File Explorer paste listener ends it the same way.</summary>
        internal static void StartFailed(Exception ex)
        {
            try { MessageBox.Show(Core.TextRuns.Boxed(UI.Words.Get("SpaceTide could not start.") + "\n\n" + ex.Message + CrashNote()), "SpaceTide", MessageBoxButton.OK, MessageBoxImage.Error); }
            catch { }
        }

        /// <summary>Where the details of an error were written; nothing when not even the data folder can be named
        /// (the message is shown all the same).</summary>
        static string CrashNote()
        {
            try { return Core.AppData.WritesHeld ? "" : "\n\n" + string.Format(UI.Words.Get("Details were written to {0}"), Path.Combine(DataDir, "crash.log")); }
            catch { return ""; }
        }

        public static void WriteCrash(string where, Exception ex)
        {
            try
            {
                if (Core.AppData.WritesHeld) return;
                var sb = new StringBuilder();
                sb.AppendLine(FormattableString.Invariant($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Unhandled exception on {where} (v{typeof(App).Assembly.GetName().Version}, {Core.OsVersion.FriendlyName})"));
                sb.AppendLine(ex?.ToString() ?? "(null)");
                sb.AppendLine();
                File.AppendAllText(Path.Combine(DataDir, "crash.log"), sb.ToString());
            }
            catch { }
        }
    }
}
