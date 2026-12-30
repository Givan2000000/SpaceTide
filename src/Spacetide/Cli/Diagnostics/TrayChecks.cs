using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        delegate bool EachMonitor(IntPtr monitor, IntPtr dc, ref RECT area, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EachMonitor each, IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] static extern IntPtr GetFocus();
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        /// <summary>Part of --tray-test, with the window open: the icon is there as long as SpaceTide runs, whatever its window does, until its box
        /// in Settings is cleared; and where a disk space alert comes up, and what it waits for.</summary>
        async Task<bool> CheckIconStays(StringBuilder sb)
        {
            bool ok = true;
            void Check(bool pass, string what)
            {
                sb.AppendLine((pass ? "PASS  " : "FAIL  ") + what);
                ok &= pass;
            }
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            async Task<bool> Until(Func<bool> holds)
            {
                for (int i = 0; i < 100 && !holds(); i++) await Task.Delay(50);
                return holds();
            }
            var settings = Settings.Current;
            var before = (settings.TrayMode, settings.StartInTray, settings.ShowTrayIcon, settings.TrayAsked);
            Window film = null;
            try
            {
                (settings.TrayMode, settings.StartInTray, settings.ShowTrayIcon) = (false, false, true);
                BackgroundTasks.Apply();
                await Idle();
                bool Ends() => !BackgroundTasks.KeepsRunning && Application.Current.ShutdownMode == ShutdownMode.OnMainWindowClose;
                Check(BackgroundTasks.HasIcon && IsVisible && Ends(), "the icon is there with the window open, and closing the window ends SpaceTide as before");
                var (usual, listed) = (WindowState, ShowInTaskbar);
                WindowState = WindowState.Minimized;
                await Idle();
                Check(BackgroundTasks.HasIcon && IsVisible && ShowInTaskbar == listed && WindowState == WindowState.Minimized, "minimized: the icon stays, and the window is minimized as before, not hidden");
                SendMessage(BackgroundTasks.TrayWindow, 0x8000 + 42, IntPtr.Zero, (IntPtr)0x0202);
                await Idle();
                Check(WindowState == usual, "a click on the icon brings the window back");

                ShowView("settings");
                var page = GetView<SettingsView>("settings");
                page.ShowCategory("general");
                await Idle();
                CheckBox Box(string name) => Descendants<CheckBox>(page).Single(b => b.IsVisible && (System.Windows.Automation.AutomationProperties.GetLabeledBy(b) as TextBlock)?.Text == Words.Get(name));
                async Task Set(string name, bool on)
                {
                    Box(name).IsChecked = on;
                    await Idle();
                }
                bool Boxes(bool icon, bool stays) => Box("Show tray icon").IsChecked == icon && Box("Keep running in the system tray").IsChecked == stays && settings.ShowTrayIcon == icon && settings.TrayMode == stays;
                Check(Boxes(true, false), "Settings: the icon is chosen, to keep running is not");
                await Set("Show tray icon", false);
                Check(!BackgroundTasks.HasIcon && Boxes(false, false) && Ends(), "its box cleared: the icon is gone at once");
                await Set("Keep running in the system tray", true);
                Check(BackgroundTasks.HasIcon && Boxes(true, true) && BackgroundTasks.KeepsRunning && Application.Current.ShutdownMode == ShutdownMode.OnExplicitShutdown, "to keep running brings the icon with it: there is no other way back to the window");
                await Set("Start in the tray at sign-in", true);
                await Set("Show tray icon", false);
                Check(!BackgroundTasks.HasIcon && Boxes(false, false) && !settings.StartInTray && Ends(), "and without the icon SpaceTide neither keeps running nor starts without a window");
                await Set("Show tray icon", true);
                Check(BackgroundTasks.HasIcon && Boxes(true, false) && Ends(), "its box ticked: it is there again");
                await Set("Keep running in the system tray", true);
                await Set("Keep running in the system tray", false);
                Check(BackgroundTasks.HasIcon && Boxes(true, false) && Ends(), "no longer to keep running takes the icon only from a closed window");

                // the card: in the corner by the clock, and not over what fills the screen
                RECT At(Window window) { GetWindowRect(new WindowInteropHelper(window).Handle, out var at); return at; }
                var full = new SpaceAlert.Item { Root = @"Q:\", Id = "sample-Q", Name = "Disk Q (Q:)", Disk = true, Free = 43L << 30, Total = 1000L << 30 };
                settings.AlertsTold[full.Id] = 1;
                SpaceAlert.StateForTest = 2;   // ("busy", with nothing there that fills the screen)
                SpaceAlert.Show(new List<SpaceAlert.Item> { full });
                var card = SpaceAlert.Shown;
                bool came = await Until(() => card.IsVisible);
                await Idle();
                var screen = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                GetMonitorInfo(MonitorFromWindow(new WindowInteropHelper(card).Handle, 2), ref screen);
                var (room, corner) = (screen.rcWork, At(card));
                Check(came && (corner.Right == room.Right || corner.Left == room.Left) && (corner.Bottom == room.Bottom || corner.Top == room.Top) && corner.Right - corner.Left > 400 && !card.IsActive && card.Topmost,
                    $"an alert is in a corner of the screen, {Say(corner)} of {Say(room)}, over other windows and without the keyboard");
                SpaceAlert.Close();
                film = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Background = System.Windows.Media.Brushes.Black, Topmost = true };
                film.Show();
                var all = screen.rcMonitor;
                SetWindowPos(new WindowInteropHelper(film).Handle, IntPtr.Zero, all.Left, all.Top, all.Right - all.Left, all.Bottom - all.Top, 0x0004);
                await Idle();
                SpaceAlert.Show(new List<SpaceAlert.Item> { full });
                card = SpaceAlert.Shown;
                await Task.Delay(2500);   // (it looks every two seconds)
                bool waited = !card.IsVisible;
                film.Close();
                film = null;
                bool after = await Until(() => card.IsVisible);
                Check(waited && after, $"while a film fills the screen it waits, and it is there after it (waited {waited}, there {after})");
                SpaceAlert.StateForTest = 4;
                Check(await Until(() => !card.IsVisible) && SpaceAlert.Shown == card, "it goes out of the way of a talk that begins");
                SpaceAlert.StateForTest = 5;
                Check(await Until(() => card.IsVisible), "and is back after it");
                card.Close();
            }
            finally
            {
                film?.Close();
                SpaceAlert.Close();
                SpaceAlert.StateForTest = null;
                settings.AlertsTold.Remove("sample-Q");
                (settings.TrayMode, settings.StartInTray, settings.ShowTrayIcon, settings.TrayAsked) = before;
                BackgroundTasks.Apply();
                Activate();   // (it was minimized, and what follows is about the keyboard in it)
            }
            return ok;
        }

        /// <summary>Part of --tray-test, with the window closed: the icon's menu, and what Stop, Pause and a scan the person starts do to a check.</summary>
        async Task<bool> CheckTrayMenu(StringBuilder sb)
        {
            bool ok = true;
            void Check(bool pass, string what)
            {
                sb.AppendLine((pass ? "PASS  " : "FAIL  ") + what);
                ok &= pass;
            }
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            async Task<bool> Until(Func<bool> holds)
            {
                for (int i = 0; i < 100 && !holds(); i++) await Task.Delay(50);
                await Idle();
                return holds();
            }
            var popup = IntPtr.Zero;
            async Task<ContextMenu> RightClick(int x, int y)
            {
                SendMessage(BackgroundTasks.TrayWindow, 0x8000 + 42, (IntPtr)((y << 16) | (x & 0xFFFF)), (IntPtr)0x007B);
                await Until(() => BackgroundTasks.OpenMenu?.IsVisible == true);
                if (BackgroundTasks.OpenMenu != null) popup = ((HwndSource)PresentationSource.FromVisual(BackgroundTasks.OpenMenu)).Handle;
                return BackgroundTasks.OpenMenu;
            }
            IEnumerable<MenuItem> Entries(ContextMenu menu) => menu.Items.OfType<MenuItem>().Skip(1);
            MenuItem Entry(ContextMenu menu, string text) => Entries(menu).SingleOrDefault(item => Equals(item.Header, Words.Get(text)));
            string Head(ContextMenu menu) => string.Join(" | ", Descendants<TextBlock>((DependencyObject)((MenuItem)menu.Items[0]).Header).Where(text => text.IsVisible && text.Text.Length > 0).Select(text => text.Text));
            void Click(MenuItem item) => item?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

            if (!GetCursorPos(out _)) Cli.Walk.PointerAnswers();
            // where the icon can be: along every edge of every screen
            var screens = new List<RECT>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr dc, ref RECT area, IntPtr data) => { screens.Add(area); return true; }, IntPtr.Zero);
            var wrong = new List<string>();
            ContextMenu before = null;
            foreach (var screen in screens)
                foreach (var (x, y) in new[] { (screen.Right - 200, screen.Bottom - 20), (screen.Right - 20, screen.Bottom - 200), (screen.Right - 200, screen.Top + 20), (screen.Left + 20, screen.Bottom - 200) })
                {
                    var menu = await RightClick(x, y);
                    if (menu == null) { wrong.Add($"none at {x},{y}"); continue; }
                    if (before != null && (before.IsOpen || ReferenceEquals(before, menu))) wrong.Add("two at once");
                    before = menu;
                    var source = (HwndSource)PresentationSource.FromVisual(menu);
                    GetWindowRect(source.Handle, out var at);
                    // the shadow has room inside the window of the menu: 8 units, at the right and below
                    double most = 9 * source.CompositionTarget.TransformToDevice.M11 + 1;
                    bool within = at.Left >= screen.Left && at.Top >= screen.Top && at.Right <= screen.Right + most && at.Bottom <= screen.Bottom + most;
                    bool beside = Math.Min(Math.Abs(at.Left - x), Math.Abs(at.Right - x)) <= most && Math.Min(Math.Abs(at.Top - y), Math.Abs(at.Bottom - y)) <= most;
                    if (!within || !beside) wrong.Add($"asked at {x},{y}, open at {Say(at)} on the screen {Say(screen)}");
                }
            Check(screens.Count > 0 && wrong.Count == 0, $"the icon's menu opens at the pointer along every edge of {screens.Count} screens, and one more right-click moves it there" + (wrong.Count > 0 ? ": " + string.Join("; ", wrong) : ""));

            var open = BackgroundTasks.OpenMenu;
            string all = string.Join(", ", Entries(open).Select(item => item.Header));
            Check(Entries(open).All(item => item.Icon != null && string.IsNullOrEmpty(item.InputGestureText)) && Entry(open, "Check now").IsEnabled && Entry(open, "Stop") == null && Head(open).Contains(Words.Get("No scheduled scans")),
                "it says what is kept an eye on (" + Head(open) + ") and offers " + all + ", each with its sign, none with a key");
            // Windows tells the windows of a program that was in front when another one is clicked: so the menu has to be in front
            bool front = GetActiveWindow() == BackgroundTasks.TrayWindow;
            async Task Leave() { SendMessage(popup, 0x001C /* another program is used now */, IntPtr.Zero, IntPtr.Zero); await Until(() => BackgroundTasks.OpenMenu == null); }
            await Leave();
            Check(front && !open.IsOpen && BackgroundTasks.OpenMenu == null, "the program is in front for it, and a click on another program closes it");

            // the keys: Esc closes it, the arrows and Enter choose
            open = await RightClick(screens[0].Right - 200, screens[0].Bottom - 20);
            async Task Press(int key)
            {
                PostMessage(GetFocus(), 0x0100, (IntPtr)key, IntPtr.Zero);
                PostMessage(GetFocus(), 0x0101, (IntPtr)key, IntPtr.Zero);
                await Task.Delay(100);
                await Idle();
            }
            bool keys = GetFocus() == BackgroundTasks.TrayWindow;
            await Press(0x28);
            await Press(0x28);
            string chosen = Entries(open).SingleOrDefault(item => item.IsHighlighted)?.Header as string;
            await Press(0x1B);
            await Until(() => !open.IsOpen);
            Check(keys && chosen == Words.Get("Search") && !open.IsOpen, "it has the keys: two times Down is on " + chosen + ", Esc closes it");
            await Leave();

            // a check whose time has come, held right where it begins
            var info = BackgroundTasks.LastSaved();
            var schedule = Settings.Current.Schedule;
            BackgroundTasks.HoldChecksForTest = true;
            Settings.Current.Schedule = ScanSchedule.Parse("every 6");
            Task MakeOld() => MakeScanOld(info);
            bool Due() => BackgroundTasks.DueNow(DateTime.Now).Count == 1;
            try
            {
                await MakeOld();
                Check(Due(), "a scan of the day before, checked every 6 hours: due");
                var round = BackgroundTasks.CheckDueForTest();
                await Until(() => BackgroundTasks.Holding);
                var screen = screens[0];
                open = await RightClick(screen.Right - 200, screen.Bottom - 20);
                Check(Entry(open, "Resume") != null && Entry(open, "Stop") != null && Entry(open, "Check now") == null && Head(open).Contains(string.Format(Words.Get("Checking {0}"), ScanSet.ShortName(info.Target))) && Head(open).Contains(Words.Get("Paused")),
                    "while a check runs the menu tells of it (" + Head(open) + ") and can pause and stop it");
                Click(Entry(open, "Stop"));
                await round;
                Check(!Due() && BackgroundTasks.LastSaved().ScannedAt < DateTime.Now.AddHours(-29), "stopped by hand, it waits for its next time instead of coming back a minute later");
                Check(await Until(() => Entry(open, "Check now")?.IsEnabled == true) && Entry(open, "Stop") == null, "the menu, still open, offers Check now again");
                await Leave();

                await MakeOld();
                int usual = _atOnce;
                _atOnce = 1;
                using (ScheduleWork("drives", "Read drive health", operation: "health"))
                {
                    round = BackgroundTasks.CheckDueForTest();
                    bool queued = await Until(() => _slots.Any(slot => slot.Waiting));
                    _slots.FirstOrDefault(slot => slot.Waiting)?.Remove();
                    await round;
                    Check(queued && !Due(), "and so does one that is taken off the list of waiting tasks");
                }
                _atOnce = usual;

                await MakeOld();
                round = BackgroundTasks.CheckDueForTest();
                await Until(() => BackgroundTasks.Holding);
                BackgroundTasks.YieldToUser();
                await round;
                Check(Due(), "ended for a scan the person starts, it is still due and comes after it");

                round = BackgroundTasks.CheckDueForTest();
                await Until(() => BackgroundTasks.Holding);
                open = await RightClick(screen.Right - 200, screen.Bottom - 20);
                Click(Entry(open, "Resume"));
                await round;
                await Leave();
                Check(!Due() && BackgroundTasks.LastSaved().ScannedAt > DateTime.Now.AddMinutes(-1), "resumed, it is made and saved, and due again in 6 hours");
                open = await RightClick(screen.Right - 200, screen.Bottom - 20);
                Check(Head(open).Contains(string.Format(Words.Get("Next check: {0}"), "").Trim()), "the menu says when the next one is: " + Head(open));
                await Leave();
                SendMessage(BackgroundTasks.TrayWindow, 0x8000 + 42, IntPtr.Zero, (IntPtr)0x0200);
                string next = string.Format(Words.Get("Next check: {0}"), "").Trim();
                Check(await Until(() => BackgroundTasks.Tip.Contains(next)) && BackgroundTasks.Tip.Length < 128, "with the pointer on it the icon says so too: " + BackgroundTasks.Tip.Replace("\n", " | "));
            }
            finally
            {
                BackgroundTasks.HoldChecksForTest = false;
                Settings.Current.Schedule = schedule;
                BackgroundTasks.Apply();
            }
            return ok;
        }

        /// <summary>The saved scan is of the day before.</summary>
        static async Task MakeScanOld(ScanCache.Info info)
        {
            await Task.Run(() =>
            {
                var tree = ScanCache.Load(info.File, Settings.Current.RecentDays);
                tree.ScannedAt = DateTime.Now.AddHours(-30);
                ScanCache.TrySave(tree);
            });
            BackgroundTasks.ForgetChecksForTest();
        }

        /// <summary>What somebody put together is there again after the window was closed: a list of files, and the place in Explore.</summary>
        async Task<bool> CheckKeptWork(StringBuilder sb)
        {
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var (state, tree) = (AppState.I, AppState.I.Tree);
            int folder = Enumerable.Range(1, tree.Count - 1).First(i => tree.IsAlive(i) && tree.IsDir(i) && tree.ChildCount[i] > 0);
            int inside = tree.ChildList[tree.ChildStart[folder]], file = Enumerable.Range(1, tree.Count - 1).First(i => tree.IsAlive(i) && !tree.IsDir(i));
            var (shown, chosen, listed) = (tree.GetPath(folder), tree.GetPath(inside), tree.GetPath(file));
            ShowView("explore");
            await Idle();
            state.OpenExploreLocation(tree.Root);
            state.Navigate(folder);
            state.Select(inside);
            await Idle();
            var pane = GetView<Views.DeleteFilesView>("delete");
            await pane.AddPaths(new[] { listed });
            bool added = pane.Picked.Files.Items.Count == 1;
            Close();
            for (int i = 0; i < 100 && (IsVisible || _hiddenSave != null); i++) await Task.Delay(50);
            bool hidden = !IsVisible;
            BackgroundTasks.ShowMain();
            await _opening;
            for (int i = 0; i < 150 && (state.Tree == null || IsBusy); i++) await Task.Delay(100);
            await Idle();
            bool list = added && hidden && ReferenceEquals(pane, GetView("delete")) && pane.Picked.Files.Items.Count == 1;
            sb.AppendLine((list ? "PASS  " : "FAIL  ") + "a list of files to delete is still there when the window opens again");
            tree = state.Tree;
            bool place = tree != null && state.ExploreRoot == tree.Root && tree.GetPath(state.Folder) == shown && state.Selected >= 0 && tree.GetPath(state.Selected) == chosen;
            sb.AppendLine((place ? "PASS  " : "FAIL  ") + $"so is the place in Explore: the charts show {shown}, {chosen} is chosen, and the location is the same" +
                (place || tree == null ? "" : $" (now {tree.GetPath(state.Folder)}, {(state.Selected < 0 ? "nothing" : tree.GetPath(state.Selected))}, {tree.GetPath(state.ExploreRoot)})"));
            pane.Picked.ClearList.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            EndUndo();
            return list && place;
        }

        /// <summary>Part of --tray-test, with the window open: what a check whose time has come does to what the person has under their hands.</summary>
        async Task<bool> CheckDueWithWindow(StringBuilder sb)
        {
            bool ok = true;
            void Check(bool pass, string what)
            {
                sb.AppendLine((pass ? "PASS  " : "FAIL  ") + what);
                ok &= pass;
            }
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var info = BackgroundTasks.LastSaved();
            var schedule = Settings.Current.Schedule;
            Settings.Current.Schedule = ScanSchedule.Parse("every 6");
            bool Due() => BackgroundTasks.DueNow(DateTime.Now).Count == 1;
            // (without its place in the change journal the scan is read again, so that what is on screen is replaced)
            async Task<FileTree> MakeDue()
            {
                if (_saving != null) await _saving;
                await MakeScanOld(info);
                AppState.I.Tree.JournalId = 0;
                return AppState.I.Tree;
            }
            try
            {
                ShowView("explore");
                var copying = GetView("copy");
                var shown = await MakeDue();
                ShowToolActivity(copying, "copy", "Copying");
                await BackgroundTasks.CheckDueForTest();
                Check(ReferenceEquals(AppState.I.Tree, shown) && Due(), "while a copy runs it waits, and is still due");
                ShowToolActivity(copying, "copy", null);
                await Idle();
                await BackgroundTasks.CheckDueForTest();
                await Idle();
                Check(!ReferenceEquals(AppState.I.Tree, shown) && !Due(), "it is made once the copy has ended");

                shown = await MakeDue();
                var list = GetView<ExploreView>("explore").TreeList;
                list.SelectedIndex = 1;
                string Selected() => AppState.I.Tree.GetPath(AppState.I.Selected);
                string selected = Selected();
                var menu = new ContextMenu { PlacementTarget = list, Items = { new MenuItem { Header = "Menu" } }, IsOpen = true };
                var tip = new ToolTip { PlacementTarget = this, Content = "Tip", IsOpen = true };
                await Idle();
                await BackgroundTasks.CheckDueForTest();
                await Idle();
                Check(!ReferenceEquals(AppState.I.Tree, shown) && menu.IsOpen && tip.IsOpen && Selected() == selected && selected != shown.RootPath, "with a menu and a tip open it is made behind them, and what was selected stays: " + selected);
                menu.IsOpen = tip.IsOpen = false;

                shown = await MakeDue();
                var dialog = new Window { Owner = this, Width = 300, Height = 200, ShowInTaskbar = false };
                bool stayed = false;
                dialog.Loaded += async (s, e) =>
                {
                    await BackgroundTasks.CheckDueForTest();
                    await Idle();
                    stayed = dialog.IsVisible && !ReferenceEquals(AppState.I.Tree, shown);
                    dialog.Close();
                };
                dialog.ShowDialog();
                Check(stayed && _current == "explore", "with a dialog open it is made behind it");
            }
            finally
            {
                Settings.Current.Schedule = schedule;
                BackgroundTasks.Apply();
            }
            return ok;
        }
    }
}
