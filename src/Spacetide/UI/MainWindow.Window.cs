using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // The main window: the window itself: interface size, placement on screen, and its own title bar.
    public partial class MainWindow
    {
        // ------------------------------------------------------------------ interface size

        /// <summary>The factor the whole interface is drawn at (Settings: Auto / Compact / Normal / Large).</summary>
        public static double UiScale { get; private set; } = 1.0;

        const double DesignWidth = 1440, DesignHeight = 900, DesignMinWidth = 1040, DesignMinHeight = 640;

        /// <summary>The width of the pages at the side as it comes and how far it can be dragged (design units).  The page
        /// itself keeps the room it is laid out for: the list beside it makes the smallest window wider by as much.</summary>
        internal const int SidebarStandard = 214, SidebarMin = 184, SidebarMax = 320;
        internal static int ClampSidebar(int width) => Math.Max(SidebarMin, Math.Min(SidebarMax, width));
        double SmallestWidth => DesignMinWidth - SidebarStandard + (Settings.Current.PagesAtSide ? Settings.Current.SidebarWidth : 0);

        void ApplySidebar()
        {
            var column = RootGrid.ColumnDefinitions[0];
            bool side = Settings.Current.PagesAtSide, shown = side && _chartRoom == ChartRoom.Page;
            PlacePages(side);
            NavRail.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            column.MinWidth = shown ? SidebarMin : 0;
            column.Width = new GridLength(shown ? Settings.Current.SidebarWidth : 0);
            FitSidebarRoom();
        }

        string _placed = "";   // the order the names stand in

        /// <summary>The names of the pages stand in the title row or in the list at the side, in the order they were given: the same
        /// buttons, moved.</summary>
        void PlacePages(bool side)
        {
            bool elsewhere = side != (NavHome.Parent == RailBrowse);
            if (!elsewhere && _placed == Settings.Current.PageOrder) return;
            _placed = Settings.Current.PageOrder;
            Tabs.Ordered = _placed.Length > 0;
            EnsureNavMap();
            var style = V.StyleOf(side ? "NavItem" : "NavTab");
            foreach (var page in PagesInOrder().Select(key => _navMap[key]).Concat(elsewhere ? new[] { NavSettings, NavAbout } : new RadioButton[0]))
            {
                var home = page == NavSettings || page == NavAbout ? side ? RailApp : OwnTabs
                    : !side ? Tabs : RailOf(PageTabs.GetGroup(page));
                ((Panel)page.Parent).Children.Remove(page);
                page.Style = style;
                if (page.Visibility == Visibility.Hidden) page.Visibility = Visibility.Visible;   // (what the title row had no room for)
                home.Children.Insert(home.Children.Count - (home == Tabs ? 1 : 0), page);   // (the menu More tools stays the last)
            }
            ApplySimple();
            FitOwnTabs();
        }

        /// <summary>View, Settings and About leave the other pages their room in a smaller window: only their icons stay, which
        /// everybody knows.</summary>
        void FitOwnTabs()
        {
            const double Smaller = 1280;
            bool icon = Settings.Current.TabIcons && !Settings.Current.PagesAtSide && TitleBar.ActualWidth < Smaller;
            foreach (var part in new ContentControl[] { ViewMenu, NavSettings, NavAbout })
            {
                PageTabs.SetIconOnly(part, icon);
                part.ToolTip = icon ? part.Content : null;
            }
        }

        void Sidebar_Click(object sender, RoutedEventArgs e) => ToggleSidebar();

        internal void ToggleSidebar() => SetPagesAtSide(!Settings.Current.PagesAtSide);

        internal void SetPagesAtSide(bool side)
        {
            var s = Settings.Current;
            s.PagesAtSide = side;
            s.Save();
            ApplySidebar();
            ApplyMinimumSize();
            if (_navMap.TryGetValue(TabOf(_current), out var item))
            {
                item.Focus();
                RevealNavItem(item);
            }
        }

        /// <summary>The sidebar widens only as far as the page keeps its room: on a screen narrower than the window's
        /// smallest width it gives way first.</summary>
        void FitSidebarRoom()
        {
            double room = RootGrid.ActualWidth > 0 ? RootGrid.ActualWidth - (DesignMinWidth - SidebarStandard) : SidebarMax;
            RootGrid.ColumnDefinitions[0].MaxWidth = Math.Max(SidebarMin, Math.Min(SidebarMax, room));
        }

        /// <summary>Settings' "Sidebar width": the sidebar at a width chosen there, kept within what it can be dragged to.</summary>
        internal void SetSidebarWidth(int width)
        {
            Settings.Current.SidebarWidth = ClampSidebar(width);
            ApplySidebar();
            ApplyMinimumSize();
        }

        void SaveSidebar()
        {
            var s = Settings.Current;
            int width = ClampSidebar((int)Math.Round(RootGrid.ColumnDefinitions[0].ActualWidth));
            // the splitter leaves the column a pixel width; keep it, and the window's smallest width, in step
            RootGrid.ColumnDefinitions[0].Width = new GridLength(width);
            if (width == s.SidebarWidth) return;
            s.SidebarWidth = width;
            s.Save();
            ApplyMinimumSize();
        }

        void Sidebar_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e) => SaveSidebar();

        void Sidebar_KeyUp(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Left || e.Key == System.Windows.Input.Key.Right) SaveSidebar();
        }

        void Sidebar_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            RootGrid.ColumnDefinitions[0].Width = new GridLength(SidebarStandard);
            RootGrid.UpdateLayout();
            SaveSidebar();
            e.Handled = true;
        }

        void ApplyMinimumSize()
        {
            var work = RoomOnScreen(this);
            MinWidth = Math.Min(SmallestWidth * UiScale, work.Width);
            MinHeight = Math.Min(DesignMinHeight * UiScale, work.Height);
        }

        /// <summary>The share of the screen's width and height a first start takes: about half its area.</summary>
        const double StartShare = 0.75;

        /// <summary>
        /// Scales everything inside the window and keeps the window itself within the screen.  The first call also
        /// chooses the start-up size: about three quarters of the usable width and height (half the area), never more
        /// than the design size and never less than the smallest size the pages are laid out for.  A 1920x1080
        /// display at Windows' 125% setting offers 1536x824 units, so the window starts at about 1150x620, centred.
        /// </summary>
        /// <summary>Text and everything else larger or smaller (Ctrl and + / -, Ctrl and the mouse wheel); 0 goes back to 100%.</summary>
        public void ChangeZoom(double step)
        {
            var s = Settings.Current;
            double z = step == 0 ? 1.0 : Settings.ClampZoom(s.Zoom + step);
            if (Math.Abs(z - s.Zoom) < 0.001 && step != 0) return;
            s.Zoom = z;
            s.Save();
            ApplyScale();
            if (ViewHost.Content is Views.SettingsView settings) settings.ZoomChanged();   // its "Zoom" says the new size
            Toast(string.Format(Words.Get(Math.Abs(z - 1) < 0.001 ? "Size {0}%" : "Size {0}%. Press Ctrl+0 to return to 100%."), Math.Round(z * 100)));
        }

        protected override void OnPreviewMouseWheel(System.Windows.Input.MouseWheelEventArgs e)
        {
            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control &&
                !(e.OriginalSource is TreemapChart map && map.ExploreMode))
            {
                ChangeZoom(e.Delta > 0 ? 0.1 : -0.1);
                e.Handled = true;
                return;
            }
            base.OnPreviewMouseWheel(e);
        }

        public void ApplyScale(bool initial = false)
        {
            double scale = Settings.Current.ScaleFactor;
            string forced = Arg("--scale");
            if (forced != null && double.TryParse(forced, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double f) && f >= 0.5 && f <= 2) scale = f;
            else if (Settings.Disabled) scale = 1.0; // test runs are always drawn at the design size
            UiScale = scale;
            Reading.SetLetters(this, scale * VisualTreeHelper.GetDpi(this).PixelsPerDip);
            RootGrid.LayoutTransform = Math.Abs(scale - 1) < 0.001 ? null : new ScaleTransform(scale, scale);
            ApplyCaption();
            CompareWindow.Open?.ApplyScale();
            var work = SystemParameters.WorkArea;
            ApplySidebar();
            ApplyMinimumSize();
            if (initial)
            {
                Width = Math.Min(work.Width, Math.Max(MinWidth, Math.Min(DesignWidth * scale, Math.Round(work.Width * StartShare))));
                Height = Math.Min(work.Height, Math.Max(MinHeight, Math.Min(DesignHeight * scale, Math.Round(work.Height * StartShare))));
            }
            else if (WindowState == WindowState.Normal)
            {
                if (Width < MinWidth) Width = MinWidth;
                if (Height < MinHeight) Height = MinHeight;
            }
        }

        protected override void OnDpiChanged(DpiScale before, DpiScale now)
        {
            base.OnDpiChanged(before, now);
            Reading.SetLetters(this, UiScale * now.PixelsPerDip);
            ApplyMinimumSize();
        }

        // ------------------------------------------------------------------ window placement

        /// <summary>Restores the last size and position, but only if it is still on a connected screen.</summary>
        void RestorePlacement()
        {
            var s = Settings.Current;
            // Sizes saved before version 2 of the placement were the old start-up size (nearly the whole screen):
            // the first start after the update uses the new, smaller default instead.
            if (s.WinLayout < 2) return;
            if (App.OneMore != null) return;     // (Windows finds one more window a place)
            if (double.IsNaN(s.WinLeft) || double.IsNaN(s.WinWidth) || s.WinWidth < MinWidth || !(s.WinHeight >= MinHeight)) return;
            // (before there is a window, this is the main screen's)
            if (Math.Abs(s.WinDpi - VisualTreeHelper.GetDpi(this).PixelsPerInchX) > 0.5)
            {
                RestoreOnOtherScale(s);
                return;
            }
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            double vr = vl + SystemParameters.VirtualScreenWidth, vb = vt + SystemParameters.VirtualScreenHeight;
            double visibleW = Math.Min(s.WinLeft + s.WinWidth, vr) - Math.Max(s.WinLeft, vl);
            double visibleH = Math.Min(s.WinTop + s.WinHeight, vb) - Math.Max(s.WinTop, vt);
            bool titleOnScreen = s.WinTop >= vt - 4 && s.WinTop + 40 <= vb;
            if (visibleW < 200 || visibleH < 120 || !titleOnScreen) return; // monitor gone: keep the centred default
            // A size remembered from before the window was fitted to the screen can be larger than the screen's usable
            // area (it was on a 1920x1080 display at 125%).  Forget it and keep the fitted, centred default.
            var work = SystemParameters.WorkArea;
            double midX = s.WinLeft + s.WinWidth / 2, midY = s.WinTop + s.WinHeight / 2;
            bool onMain = midX >= work.Left && midX < work.Right && midY >= work.Top && midY < work.Bottom;
            if (onMain && !s.WinMaximized && (s.WinWidth > work.Width || s.WinHeight > work.Height)) return;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = s.WinLeft;
            Top = s.WinTop;
            Width = Math.Min(s.WinWidth, SystemParameters.VirtualScreenWidth);
            Height = Math.Min(s.WinHeight, SystemParameters.VirtualScreenHeight);
            if (onMain)
            {
                // always the whole window on the screen: never off an edge, never under the taskbar
                Width = Math.Min(Width, work.Width);
                Height = Math.Min(Height, work.Height);
                Left = Math.Max(work.Left, Math.Min(Left, work.Right - Width));
                Top = Math.Max(work.Top, Math.Min(Top, work.Bottom - Height));
            }
            if (s.WinMaximized) SourceInitialized += (o, e) => WindowState = WindowState.Maximized;
        }

        /// <summary>On a screen of another scale than the main one's, WPF places a new window as if it had the main one's: it would
        /// open elsewhere and in another size.  There it is put in place in pixels, once it exists.</summary>
        void RestoreOnOtherScale(Settings s)
        {
            int Pixels(double units) => (int)Math.Round(units * s.WinDpi / 96);
            var place = new RECT { Left = Pixels(s.WinLeft), Top = Pixels(s.WinTop), Right = Pixels(s.WinLeft + s.WinWidth), Bottom = Pixels(s.WinTop + s.WinHeight) };
            var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
            var screen = MonitorFromRect(ref place, 0 /* none: that screen is gone */);
            if (screen == IntPtr.Zero || !GetMonitorInfo(screen, ref info)) return;
            int width = Math.Min(place.Right - place.Left, info.rcWork.Right - info.rcWork.Left), height = Math.Min(place.Bottom - place.Top, info.rcWork.Bottom - info.rcWork.Top);
            int left = Math.Max(info.rcWork.Left, Math.Min(place.Left, info.rcWork.Right - width)), top = Math.Max(info.rcWork.Top, Math.Min(place.Top, info.rcWork.Bottom - height));
            SourceInitialized += (o, e) =>
            {
                var window = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                // (twice: as it comes to that screen, Windows gives it a size to go with the other scale)
                for (int i = 0; i < 2; i++) SetWindowPos(window, IntPtr.Zero, left, top, width, height, 0x0004 /* keep the order */ | 0x0010 /* do not activate */);
                if (s.WinMaximized) WindowState = WindowState.Maximized;
            };
        }

        void SavePlacement()
        {
            if (Settings.Disabled || App.OneMore != null) return;
            var s = Settings.Current;
            var r = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
            if (!r.IsEmpty && r.Width > 0)
            {
                s.WinLeft = r.Left;
                s.WinTop = r.Top;
                s.WinWidth = r.Width;
                s.WinHeight = r.Height;
            }
            s.WinMaximized = (WindowState == WindowState.Minimized ? _beforeMinimize : WindowState) == WindowState.Maximized;
            s.WinDpi = VisualTreeHelper.GetDpi(this).PixelsPerInchX;
            s.WinLayout = 2;
            s.Save();
        }

        // ------------------------------------------------------------------ the chart on the whole window or screen

        const double TitleHeight = 38, StatusHeight = 26;

        ChartRoom _chartRoom;
        bool _covering;
        WINDOWPLACEMENT _placement;
        WindowStyle _windowStyle;
        ResizeMode _resizeMode;
        Thickness _resizeBorder;

        /// <summary>
        /// Gives Explore's chart the room the page asks for.  On the whole window the list of tools and the status
        /// line step aside; on the whole screen the title bar goes too and the window covers the screen, taskbar
        /// included.  Back on the page everything is where it was - the window maximised again if it was.
        /// </summary>
        public void SetChartRoom(ChartRoom room)
        {
            if (room == _chartRoom) return;
            _chartRoom = room;
            PlaceExplorePath();
            bool wide = room != ChartRoom.Page, screen = room == ChartRoom.Screen;
            StatusBar.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
            ApplySidebar();
            StatusRow.Height = new GridLength(wide ? 0 : StatusHeight);
            ShowKeyRow();
            ShowTasks();
            TitleBar.Visibility = screen ? Visibility.Collapsed : Visibility.Visible;
            ApplyCaption();
            CoverScreen(screen);
        }

        /// <summary>The strip at the top of the window that Windows takes for its title bar (drag to move, double
        /// click to maximise): as high as the title bar is drawn - and nothing while the chart has the whole screen,
        /// where the top of the window is the page's own buttons.</summary>
        void ApplyCaption()
        {
            double height = _chartRoom == ChartRoom.Screen ? 0 : TitleHeight;
            RootGrid.RowDefinitions[0].Height = new GridLength(height);
            var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(this);
            if (chrome != null) chrome.CaptionHeight = height * UiScale;
        }

        internal void ApplyLayout(bool redraw = true)
        {
            LayoutMetrics.Apply();
            ApplyEdge();
            // A simultaneous palette change already redraws the custom bars and charts.
            if (redraw)
                foreach (var view in _views.Values) Redraw(view);
            RedrawRows();   // (the size bars move behind the rows, or to a column of their own)
        }

        /// <summary>The window as it is without a chart filling it (before it closes or hides, so that its own size
        /// and place are what is remembered).</summary>
        void LeaveChartRoom()
        {
            if (_chartRoom == ChartRoom.Page) return;
            if (_views.TryGetValue("explore", out var explore) && explore is ExploreView page) page.LeaveFull();
            SetChartRoom(ChartRoom.Page);
        }

        /// <summary>
        /// Puts the window over the whole of the screen it is on, or back where it was.  Windows takes a window that
        /// covers a screen for a full-screen one and keeps the taskbar under it; staying on top while it is the
        /// active window makes sure of that, and stepping down when another window is chosen lets that one show.
        /// </summary>
        void CoverScreen(bool on)
        {
            if (on == _covering) return;
            // a window kept off the screen for a picture or a check is never moved onto it (but in the runs that check just this)
            if (App.Unattended && Arg("--cover-test") == null && Arg("--input-test") == null) return;
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(this);
            if (on)
            {
                var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
                var placement = new WINDOWPLACEMENT { length = System.Runtime.InteropServices.Marshal.SizeOf(typeof(WINDOWPLACEMENT)) };
                if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2 /* the nearest screen */), ref info) || !GetWindowPlacement(hwnd, ref placement)) return;
                _placement = placement;
                _windowStyle = WindowStyle;
                _resizeMode = ResizeMode;
                _resizeBorder = chrome?.ResizeBorderThickness ?? default;
                _covering = true;
                // Maximised keeps clear of the taskbar: the window is put back to normal, straight onto the whole screen.
                // (Restored to its own size first, it would show at that size between the two.)  The place is in the
                // screen's work area coordinates, as WPF counts them too.
                if (placement.showCmd == 3 /* maximised */)
                {
                    var cover = placement;
                    int dx = info.rcWork.Left - info.rcMonitor.Left, dy = info.rcWork.Top - info.rcMonitor.Top;
                    cover.showCmd = 1; // normal
                    cover.rcNormalPosition = new RECT { Left = info.rcMonitor.Left - dx, Top = info.rcMonitor.Top - dy,
                        Right = info.rcMonitor.Right - dx, Bottom = info.rcMonitor.Bottom - dy };
                    SetWindowPlacement(hwnd, ref cover);
                }
                // Hiding the WPF title bar alone leaves Windows able to paint its caption over the chart.
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;   // no edges to drag at the screen's edges
                if (chrome != null) chrome.ResizeBorderThickness = new Thickness(0);
                SetWindowPos(hwnd, IntPtr.Zero, info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right - info.rcMonitor.Left,
                    info.rcMonitor.Bottom - info.rcMonitor.Top, 0x0004 /* keep the order */ | 0x0020 /* frame changed */);
                Topmost = IsActive;
            }
            else
            {
                _covering = false;
                Topmost = false;
                WindowStyle = _windowStyle;
                ResizeMode = _resizeMode;
                if (chrome != null) chrome.ResizeBorderThickness = _resizeBorder;
                // Back to maximised in one step: maximise from the screen, then give back the size it restores to (set
                // first, the place would show the window at that size between the two).
                if (_placement.showCmd == 3) ShowWindow(hwnd, 3);
                SetWindowPlacement(hwnd, ref _placement);
            }
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            (ViewHost.Content as HomeView)?.Returned();
            MovedAway.Look(this);
            PasteHere.Look(this);
            PasteChoices();
            Labels.TakeIn();
            if (_covering) Topmost = true;
        }

        // A check box of File Explorer's copy window, clicked while this window was behind it, shows here too.
        async void PasteChoices()
        {
            if (!await Settings.Current.TakePasteChoices() || IsClosed) return;
            if (_views.TryGetValue("copy", out var view) && view is Views.CopyView copy) copy.ShowAutoVerify();
            (ViewHost.Content as Views.SettingsView)?.Activated();
        }

        protected override void OnDeactivated(EventArgs e)
        {
            base.OnDeactivated(e);
            if (_covering) Topmost = false;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        internal struct RECT { public int Left, Top, Right, Bottom; }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        internal struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct WINDOWPLACEMENT { public int length, flags, showCmd, minX, minY, maxX, maxY; public RECT rcNormalPosition; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern IntPtr MonitorFromWindow(IntPtr window, int flags);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr MonitorFromRect(ref RECT place, int flags);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        /// <summary>The top and the bottom, in pixels, of the screen this window is on, without the taskbar.</summary>
        internal static (double Top, double Bottom) ScreenOf(Window window)
        {
            var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
            return GetMonitorInfo(MonitorFromWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle, 2 /* the nearest screen */), ref info)
                ? (info.rcWork.Top, info.rcWork.Bottom) : (0, SystemParameters.PrimaryScreenHeight);
        }

        /// <summary>How large the screen is that a window stands on, without the taskbar, in the units windows are measured in.
        /// None given: the screen of the app's window.</summary>
        internal static Size RoomOnScreen(Window window)
        {
            window ??= Application.Current.MainWindow;
            var handle = window == null ? IntPtr.Zero : new System.Windows.Interop.WindowInteropHelper(window).Handle;
            var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
            if (handle == IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(handle, 2), ref info)) return SystemParameters.WorkArea.Size;   // (not there yet: it opens on the main screen)
            var scale = VisualTreeHelper.GetDpi(window);
            return new Size((info.rcWork.Right - info.rcWork.Left) / scale.DpiScaleX, (info.rcWork.Bottom - info.rcWork.Top) / scale.DpiScaleY);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool GetWindowPlacement(IntPtr window, ref WINDOWPLACEMENT placement);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetWindowPlacement(IntPtr window, ref WINDOWPLACEMENT placement);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr window, int command);

        // ------------------------------------------------------------------ window chrome

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        static readonly bool WindowsDrawsEdge = Environment.OSVersion.Version.Build >= 22000;

        /// <summary>A fine line around the window, so that it stands out from what lies behind it.  Windows 11 draws it, with
        /// its own round corners; before that the window draws it.  The Classic layout keeps the window it had.</summary>
        internal void ApplyEdge()
        {
            EdgeOf(this, RootBorder, _covering);
            CompareWindow.Open?.ApplyEdge();
        }

        internal static void EdgeOf(Window window, Border frame, bool covering = false)
        {
            bool plain = Settings.Current.UseClassicLayout;
            if (WindowsDrawsEdge)
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                uint edge = Theme.Look.Edge;
                int corners = 2 /* round */, line = plain ? -1 /* the color Windows picks */ : (int)((edge & 0xFF) << 16 | edge & 0xFF00 | edge >> 16 & 0xFF);
                DwmSetWindowAttribute(hwnd, 33, ref corners, 4);
                DwmSetWindowAttribute(hwnd, 34, ref line, 4);
            }
            else frame.BorderThickness = new Thickness(plain || window.WindowState == WindowState.Maximized || covering ? 0 : 1);
        }

        void UpdateMaxState()
        {
            ShowMaxState(this, RootBorder, MaxBtn, MaxIcon);
            ApplyEdge();
        }

        internal static void ShowMaxState(Window window, Border frame, Button button, System.Windows.Shapes.Path icon)
        {
            double pad = SystemParameters.WindowResizeBorderThickness.Left + 4;
            bool full = window.WindowState == WindowState.Maximized;
            frame.Padding = new Thickness(full ? pad : 0);
            icon.Data = Visuals.Icon(full ? "IcRestore" : "IcMaximize");
            button.ToolTip = full ? Words.Get("Restore") : Words.Get("Maximize");
        }

        // ------------------------------------------------------------------ moving the window

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        Point? _tabHeld;   // where a tab was pressed that may yet be dragged

        /// <summary>Windows moves the window by what is empty in the title row, and the tabs leave little of that.  A tab
        /// moves it too when it is pulled out of the row (a click opens its page; along the row the tab itself is moved, OrderPages),
        /// and so does what is empty in the row below.</summary>
        void MoveByTopRows()
        {
            bool page = false;
            TitleBar.PreviewMouseLeftButtonDown += (s, e) =>
            {
                _tabHeld = OnTab(e.GetPosition(TitleBar)) ? e.GetPosition(this) : (Point?)null;
                TabUnder(e, out var tab);
                page = tab?.Parent == Tabs;
            };
            TitleBar.PreviewMouseLeftButtonUp += (s, e) => _tabHeld = null;
            TitleBar.PreviewMouseMove += (s, e) =>
            {
                if (_tabHeld == null) return;
                var way = e.GetPosition(this) - _tabHeld.Value;
                bool held = e.LeftButton == MouseButtonState.Pressed;
                if (held && way.Length < 8) return;   // a click with an unsteady hand
                _tabHeld = null;
                if (!held || page && Math.Abs(way.X) > Math.Abs(way.Y)) return;
                Mouse.Capture(null);   // the tab is let go: its page does not open
                HoldCaption();
            };
            NavigationBand.MouseLeftButtonDown += (s, e) =>
            {
                var at = e.GetPosition(NavigationBand);
                // (an open menu of this row gets the click that closes it, wherever it was)
                if (!new Rect(NavigationBand.RenderSize).Contains(at) || !IsEmpty(NavigationBand, at)) return;
                e.Handled = true;
                if (e.ClickCount == 2) Max_Click(s, e);
                else HoldCaption();
            };
        }

        /// <summary>From here Windows moves the window as if its title bar had been pressed: snapping, and away from maximized.</summary>
        void HoldCaption() => SendMessage(new System.Windows.Interop.WindowInteropHelper(this).Handle, 0xA1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);

        bool OnTab(Point at)
        {
            for (DependencyObject hit = V.Seen(TitleBar.InputHitTest(at)); hit != null && hit != TitleBar; hit = VisualTreeHelper.GetParent(hit))
                if (hit == Tabs || hit == OwnTabs) return true;
            return false;
        }

        /// <summary>Nothing there takes a click, a button that is off neither.</summary>
        static bool IsEmpty(UIElement row, Point at)
        {
            for (var hit = VisualTreeHelper.HitTest(row, at)?.VisualHit; hit != null && hit != row; hit = VisualTreeHelper.GetParent(hit))
                if (hit is UIElement { Focusable: true }) return false;
            return true;
        }

        void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void Max_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        void Close_Click(object sender, RoutedEventArgs e) => Close();

        void ShowAccessStatus(bool administrator)
        {
#if TESTS
            administrator |= Actions.Film != null;
#endif
            AccessStatus.Text = administrator ? Words.Get("Administrator") : Words.Get("Standard permissions");
            AccessShield.Visibility = administrator ? Visibility.Visible : Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetName(AccessStatus, administrator ? Words.Get("Running as administrator") : Words.Get("Running with standard permissions"));
            AccessFact.ToolTip = administrator
                ? Words.Get("SpaceTide runs as administrator, so your scans are at their fastest.")
                : Words.Get("SpaceTide sees the folders you can open. As administrator it sees all of them, and scans much faster.");
        }

        /// <summary>Fast scan is in use when the app has administrator rights and standard scans were not asked for.</summary>
        internal static bool FastScanOn => Elevation.IsAdministrator && Settings.Current.ScanWith != ScanMethod.Enumerate;

        /// <summary>The memory figure in the status line: shown unless Settings (Appearance, Memory use) turns it off.</summary>
        public void ApplyMemoryUse()
        {
            MemoryUse.AsShare = Settings.Current.MemoryAsShare;
            MemoryUse.Visibility = Settings.Current.ShowMemory ? Visibility.Visible : Visibility.Collapsed;
        }

        internal void EnableFastScan()
        {
            var s = Settings.Current;
            if (s.ScanWith == ScanMethod.Enumerate)
            {
                s.ScanWith = ScanMethod.Auto;
                s.Save();
            }
            if (Elevation.IsAdministrator) Toast(Words.Get("Fast scan is on"), kind: NoteKind.Done);
            else RequestElevation();
            UpdateScanModeControls();
        }

        void UpdateScanModeControls()
        {
            UpdateAdminNotice();
            if (_views.TryGetValue("settings", out var settingsPage)) (settingsPage as SettingsView)?.Refresh();
            if (_views.TryGetValue("home", out var homePage)) (homePage as HomeView)?.Refresh();   // its drive cards say how each drive will be read
        }

        /// <summary>The startup message about Fast scan, while it shows: gone once Fast scan is in use, otherwise
        /// saying what it takes - a restart as administrator, or the switch turned back on.</summary>
        void UpdateAdminNotice()
        {
            if (AdminNotice.Visibility != Visibility.Visible) return;
            if (FastScanOn) AdminNotice.Visibility = Visibility.Collapsed;
            else if (!Equals(AdminNotice.Tag, "Closing")) AdminNotice.Tag = Settings.Current.ScanWith == ScanMethod.Enumerate ? "Off" : null;
        }

        /// <summary>The cross asks whether the reminder is to come back; once more, it closes without an answer.</summary>
        void CloseAdminNotice_Click(object sender, RoutedEventArgs e)
        {
            if (Equals(AdminNotice.Tag, "Closing")) AdminNotice.Visibility = Visibility.Collapsed;
            else AdminNotice.Tag = "Closing";
        }

        void ShowNoticeAgain_Click(object sender, RoutedEventArgs e) => AdminNotice.Visibility = Visibility.Collapsed;

        void HideNotice_Click(object sender, RoutedEventArgs e)
        {
            AdminNotice.Visibility = Visibility.Collapsed;
            Settings.Current.HideAdminNotice = true;
            Settings.Current.Save();
            if (_views.TryGetValue("settings", out var settingsPage)) (settingsPage as SettingsView)?.Refresh();
        }

        /// <summary>"Always start as administrator" in the message, as Settings has it.</summary>
        internal void RefreshStartupReminder() => AdminNotice.DataContext = Settings.Current.AlwaysAdmin;

        void AlwaysAdmin_Click(object sender, RoutedEventArgs e)
        {
            Settings.Current.AlwaysAdmin = ((CheckBox)sender).IsChecked == true;
            RefreshStartupReminder();
            Settings.Current.Save();
            if (_views.TryGetValue("settings", out var settingsPage)) (settingsPage as SettingsView)?.Refresh();
        }

        /// <summary>The message's button: Fast scan switched off is turned back on (with the question about a restart
        /// when that needs one); otherwise SpaceTide restarts as administrator.</summary>
        void AdminNoticeAction_Click(object sender, RoutedEventArgs e)
        {
            if (Settings.Current.ScanWith == ScanMethod.Enumerate) EnableFastScan();
            else RestartAsAdmin();
        }

        void EnableFastScan_Click(object sender, RoutedEventArgs e) => EnableFastScan();

        public void RequestElevation()
        {
            if (Elevation.IsAdministrator) return;
            var always = new CheckBox { Content = Words.Get("Always start as administrator"), IsChecked = Settings.Current.AlwaysAdmin };
            if (!Dialogs.Confirm(this, Words.Get("Restart as administrator?"),
                    Words.Get(ViewHost.Content is RecoverView ? "Recover needs administrator rights to read deleted files from the selected drives." :
                    "Fast scan is much quicker and also sees folders you normally can’t open.") +
                    "\n\n" + Words.Get("Windows will ask for your permission."),
                    Words.Get("Restart as administrator"), choice: always))
                return;
            if (Settings.Current.AlwaysAdmin != (always.IsChecked == true)) AlwaysAdmin_Click(always, null);
            RestartAsAdmin();
        }

        internal void RestartAsAdmin()
        {
            if (!RestartNow()) return;
            if (Elevation.RelaunchElevated(RestartArguments(), restarting: true))
            {
                _scanCts?.Cancel();
                StopAndExit();
            }
        }

        bool RestartNow()
        {
            if (WorkRunning() && !Dialogs.Confirm(this, Words.Get("Restart SpaceTide now?"), Words.Get("Work in progress will stop."), Words.Get("Restart now"))) return false;
            Settings.Current.WaitForSave();   // (the new one starts with them)
            return true;
        }

        /// <summary>Closes SpaceTide and opens it again where it was, as it runs now (for a new display language).</summary>
        internal void Restart()
        {
            if (!RestartNow()) return;
            // (the open scan reopens from where it is saved, so it is made again only if scans are not kept)
            if (Elevation.Restart(RestartArguments(rescan: !Settings.Current.ReopenLastScan)))
            {
                _scanCts?.Cancel();
                StopAndExit();
            }
        }

        /// <summary>One more SpaceTide beside this one, with Commander at a folder (null: This PC).</summary>
        internal void OpenWindow(string folder)
        {
            Settings.Current.WaitForSave();   // (the new one starts with them)
            if (!Elevation.Restart("--window " + QuoteArg(folder ?? "."), beside: true)) Toast(Words.Get("Could not open one more window."), kind: NoteKind.Problem);
        }

        // What the new SpaceTide opens: the drives Recover was searching, or the scan being made now, or (rescan) the
        // one open now.
        string RestartArguments(bool rescan = true)
        {
            string recover = ViewHost.Content is RecoverView recovery && !string.IsNullOrEmpty(recovery.SelectedLocations) ? "--recover-locations " + QuoteArg(recovery.SelectedLocations) : null;
            if (App.OneMore != null)   // (it opens beside the first window again, in the folder it was in)
            {
                string folder = _views.TryGetValue("commander", out var view) && view is CommanderView files ? files.Folder : App.OneMore;
                return "--window " + QuoteArg(string.IsNullOrEmpty(folder) ? "." : folder) + (recover == null ? "" : " " + recover);
            }
            var t = AppState.I.Tree;
            string target = AppState.I.IsScanning ? _scanPath : !rescan ? null :
                string.IsNullOrEmpty(t?.RequestedPath) ? t?.RootPath : t.RequestedPath;
            return recover ?? (string.IsNullOrEmpty(target) ? "--no-elevate" : "--scan " + QuoteArg(target));
        }

        /// <summary>Quotes a path for a command line (ShellIntegration.QuoteArg, which the paste listener uses without WPF).</summary>
        public static string QuoteArg(string path) => ShellIntegration.QuoteArg(path);
    }
}
