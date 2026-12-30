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
    // The main window: the notification area: closing to it, and coming back.
    public partial class MainWindow
    {
        // ------------------------------------------------------------------ notification area

        /// <summary>
        /// The window goes; the app stays in the notification area.  The scan is saved and let go of (a whole drive
        /// is hundreds of megabytes), and opened again from the saved copy when the window comes back.
        /// </summary>
        void HideToTray()
        {
            LeaveChartRoom();   // it comes back as a window, whatever the chart filled
            SavePlacement();
            Hide();
            if (!Settings.Current.TrayHintShown)
            {
                Settings.Current.TrayHintShown = true;
                Settings.Current.Save();
                BackgroundTasks.Notify(Words.Get("SpaceTide is still running. Click the tray icon to reopen it, or right-click and choose Exit."));
            }
            // the workers and their controls stay until they are done; what they found, and a list or marks somebody made, stay for the next open
            bool holds = _transfers.Cast<FrameworkElement>().Concat(_deletions).Concat(_views.Values).Any(page => page is IHoldsWork { HoldsWork: true });
            bool works = Works;
            _keptTrayWork = works || holds;
            _keptResults = holds || works && MakesResults;
            if (_keptTrayWork) RestLater();
            else _ = LetGo();
        }

        /// <summary>Something runs or waits whose results are only in its page: not a scan or a check of one.</summary>
        bool MakesResults => _cards.Count > 0 || Tasks.Any(row => row.Page != "home") || _slots.Any(slot => slot.Waiting && slot.Page != "home");

        /// <summary>The window is closed and nothing runs in it: the scan is saved and let go of, and the pages with it.</summary>
        async Task LetGo()
        {
            _keptTrayWork = false;
            SaveHistoryNow();
            SaveNow();
            var t = AppState.I.Tree;
            var inFlight = _saving;
            bool changed = OpenScanNeedsSave(t);
            // Let go of the scan at once; the save below holds its own reference until the file is written, and a
            // window opened again meanwhile waits for it (ShowFromTray), so it never opens an older copy.
            _savedTree = null;
            _hiddenFolder = AppState.I.BrowseTarget;
            _hiddenZoom = AppState.I.FolderTarget;
            _hiddenChoice = t != null && AppState.I.Selected >= 0 ? t.GetPath(AppState.I.Selected) : null;
            AppState.I.Release();
            ForgetLoads();
            RebuildViews();
            ForgetKeys();
            var saving = _hiddenSave = SaveHidden(changed ? t : null, inFlight, _hiddenSave);
            t = null;
            await saving;
            // finished tasks can keep what their work referred to (the scan): let go of them too
            if (_hiddenSave == saving) _hiddenSave = null;
            if (_saving != null && _saving.IsCompleted) _saving = null;
            if (IsVisible) return;
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            TrimWorkingSet();   // what Task Manager shows drops to what the icon really needs
            _managedAtRest = _ownAtRest = 0;
            RestLater();   // once more in a moment: a chart just painted and a read under way still held the scan
        }

        /// <summary>(On its own: the save needs a reference that letting go of the scan does not take away.)</summary>
        static Task SaveHidden(FileTree changed, Task inFlight, Task before) => Task.Run(() =>
        {
            foreach (var earlier in new[] { inFlight, before })
                try { earlier?.Wait(); } catch { }
            if (changed != null) ScanCache.TrySave(changed);
        });

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        internal static void TrimWorkingSet()
        {
            try { SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1)); } catch { }
        }

        bool _keptTrayWork, _keptResults;
        WindowState _beforeMinimize = WindowState.Normal;
        Task _hiddenSave;   // the save made when the window was closed to the notification area
        string _hiddenFolder, _hiddenZoom, _hiddenChoice;   // the folder that was open then, the one the charts showed, and what was chosen

        /// <summary>The window was really closed (it cannot be shown again; a new one is made instead).</summary>
        public bool IsClosed { get; private set; }

        /// <summary>Back from the notification area: the window, and the saved scan in it.</summary>
        public Task ShowFromTray()
        {
            bool hidden = !IsVisible;
            if (hidden) Show();
            BackgroundTasks.StayOnce(false);
            if (WindowState == WindowState.Minimized) WindowState = _beforeMinimize;
            if (ShowActivated) Activate();   // test windows (off-screen) never take the focus from the person at the PC
            if (hidden) ShowQuestions();
            if (hidden) _opening = ReopenAfterTray();
            return _opening;
        }

        /// <summary>In front of the others: what was chosen in a window beside it goes on here.</summary>
        internal void Front()
        {
            if (!IsVisible) _ = ShowFromTray();
            if (WindowState == WindowState.Minimized) WindowState = _beforeMinimize;
            if (ShowActivated) Activate();
        }

        /// <summary>A question that came while the window was closed has none to belong to. It comes to the front of the window
        /// again, which takes no click until it is answered: behind it, SpaceTide would seem to be stuck.</summary>
        void ShowQuestions()
        {
            if (!System.Windows.Interop.ComponentDispatcher.IsThreadModal) return;
            foreach (Window box in Application.Current.Windows)
                if (box != this && box.IsVisible && box.Owner == null)
                    SetWindowPos(new System.Windows.Interop.WindowInteropHelper(box).Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | (ShowActivated ? 0u : 0x0010));   // (HWND_TOP; its size and place stay)
        }

        async Task ReopenAfterTray()
        {
            if (_keptTrayWork) { _keptTrayWork = false; return; }
            if (_hiddenSave is { IsCompleted: false } saving) await saving;
            if (!IsVisible || AppState.I.Tree != null || IsBusy || !Settings.Current.ReopenLastScan) return;
            if (_current != "explore") _askedPage = _current;   // back where it was left
            await OpenLastScan();
            var state = AppState.I;
            if (state.Tree is FileTree tree && state.Folder == tree.Root)   // (nobody went elsewhere meanwhile)
            {
                bool untouched = state.Selected == state.Folder;
                if (tree.FindByPath(_hiddenFolder) is int folder && folder >= 0) state.Open(folder);
                int zoom = tree.FindByPath(_hiddenZoom), chosen = tree.FindByPath(_hiddenChoice);
                if (zoom >= 0 && tree.IsAncestorOrSelf(state.ExploreRoot, zoom)) state.Navigate(zoom, pushHistory: false);
                if (untouched && chosen >= 0 && tree.IsAncestorOrSelf(state.ExploreRoot, chosen)) state.Select(chosen);
            }
            _hiddenFolder = _hiddenZoom = _hiddenChoice = null;
        }

        Task _opening = Task.FromResult(0);   // the saved scan being opened as the window appears

        /// <summary>Once the window shows what it opens with (its last scan) and nothing is running in it.</summary>
        internal async Task WhenSettled()
        {
            for (int i = 0; i < 50 && !IsLoaded; i++) await Task.Delay(100);
            try { await _opening; } catch { }
            for (int i = 0; i < 300 && IsBusy; i++) await Task.Delay(100);
        }

        /// <summary>The alerts were changed on their card.</summary>
        internal void ShowAlertSettings()
        {
            if (_views.TryGetValue("settings", out var page)) (page as SettingsView)?.ShowAlerts();
        }

        /// <summary>The dot on the button in the taskbar.</summary>
        internal void Sign(bool on)
        {
            if (!on && TaskbarItemInfo == null) return;
            // A desktop without an Explorer taskbar can decline the overlay while a scan is starting.
            try { (TaskbarItemInfo ??= new System.Windows.Shell.TaskbarItemInfo()).Overlay = on ? ScanSign.Dot : null; }
            catch (Exception ex) when (ex is NotImplementedException or System.Runtime.InteropServices.COMException) { }
        }

        /// <summary>A scan runs, in view or behind it.</summary>
        internal bool Scans => AppState.I.IsScanning || _scansBehind.Count > 0;

        /// <param name="places">What is checked, as people read it.</param>
        internal void ShowBackgroundCheck(string places, ScanProgress progress, Action stop = null, bool stopping = false)
        {
            if (!_views.TryGetValue("home", out var home))
            {
                if (progress == null || !IsVisible) return;
                home = GetView("home");
            }
            string detail = progress == null ? null : string.Format(Words.Get("Checking {0}"), places);
            ShowToolActivity(home, "home", detail, stop, stopping, operation: "background-check",
                fraction: progress?.Fraction ?? -1, pause: progress?.Pause, now: progress == null ? null : ScanProgress.Said(progress.Phase, Words.Get));
        }

        /// <summary>The Overview page shows the scans' ages and sizes again (after a background check).</summary>
        internal void RefreshOverview()
        {
            if (_views.TryGetValue("home", out var v)) (v as HomeView)?.Refresh();
        }

        /// <summary>A check while the window is open: the scan on screen is brought up to date behind the page.</summary>
        /// <returns>False when it gave way to something the person started: it is done later.</returns>
        internal async Task<bool> CheckQuietly(bool scheduled)
        {
            var t = AppState.I.Tree;
            if (t == null || IsBusy || ScanSet.Parts(t.Target).Any(place => ReaderOf(place) != null)) return false;
            if (Wsl.Touches(t.Target)) return true;   // (a Linux distro is never started by a check)
            _quietEnded = false;
            // (a drive without a usable change journal is read again)
            await UpdateBehindThePage(t, Words.Age(t.ScannedAt.ToUniversalTime().ToFileTimeUtc()),
                scheduled || t.IsSet || !t.ChecksByListing, scheduled: scheduled);
            if (_quietEnded && _quietStopped) BackgroundTasks.StopChecks();
            return _quietEnded;
        }

        bool _quietEnded;   // it was not ended by something else that began

        internal ScanProgress QuietProgress => _quietUpdate ? _quietProgress : null;

        internal void StopQuietUpdate(bool keep = true)
        {
            if (_quietUpdate && _quietProgress != null) _quietProgress.KeepFinished = keep;
            _quietStopped = true;
            _quietCts?.Cancel();
        }
    }
}
