using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using Spacetide.UI.Controls;

namespace Spacetide.UI
{
    /// <summary>
    /// The icon in the notification area, made with Windows' own Shell_NotifyIcon (no Windows Forms): a hidden
    /// message-only window receives its clicks.  The icon comes back by itself when Explorer restarts.
    /// </summary>
    sealed class TrayIcon : IDisposable
    {
        const int WM_APP_TRAY = 0x8000 + 42, WM_CONTEXTMENU = 0x007B, WM_MOUSEMOVE = 0x0200, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203;
        const int NIN_SELECT = 0x0400, NIN_KEYSELECT = 0x0401, NIN_BALLOONUSERCLICK = 0x0405;
        const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
        const int NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_INFO = 0x10, NIF_SHOWTIP = 0x80;
        const int NIIF_USER = 4, NIIF_LARGE_ICON = 0x20, NOTIFYICON_VERSION_4 = 4;

        const int Pace = 100;   // milliseconds between two pictures of the turning ring

        readonly HwndSource _window;
        readonly IntPtr _handle;
        readonly int _taskbarCreated;
        IntPtr _icon, _usual, _signed, _large;
        string _tip = "SpaceTide";
        bool _added;
        readonly object _turns = new object();
        readonly IntPtr[] _turned = new IntPtr[ScanSign.Steps];
        Timer _turn;
        int _step;

        /// <summary>A click on the icon (or Enter on it).</summary>
        public event Action Clicked;
        /// <summary>Right click: where the menu should open, in screen pixels.</summary>
        public event Action<Point> MenuRequested;
        /// <summary>The pointer moves over the icon.</summary>
        public event Action Hovered;
        /// <summary>A click on the last notification.</summary>
        public event Action NotificationClicked;

#if TESTS
        internal IntPtr Handle => _handle;
        internal string Tip => _tip;
        /// <summary>The icon in view: "usual", "dot" or "ring", and how many pictures of the ring were shown.</summary>
        internal (string Kind, int Shown) Look => (_icon == _usual ? "usual" : _icon == _signed ? "dot" : "ring", Volatile.Read(ref _step));
#endif

        /// <summary>Windows accepted the icon.</summary>
        public bool Added => _added;

        public TrayIcon()
        {
            // A window of its own that is never shown, and as a tool window never in Alt+Tab.  Not a message-only one
            // (parent HWND_MESSAGE): Windows sends "TaskbarCreated" to top-level windows only, so after Explorer started
            // again the icon - and with it Exit, which is in its menu alone - never came back.
            _window = new HwndSource(new HwndSourceParameters("SpacetideTray") { Width = 0, Height = 0, WindowStyle = 0, ExtendedWindowStyle = 0x80 });
            _window.AddHook(Hook);
            _handle = _window.Handle;
            _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
            _icon = _usual = LoadAppIcon(49);
            Add();
        }

        public void SetTip(string text)
        {
            _tip = string.IsNullOrEmpty(text) ? "SpaceTide" : text.Length > 127 ? text.Substring(0, NameText.Whole(text, 126, -1)) + "…" : text;
            var d = Data(NIF_TIP | NIF_SHOWTIP);
            Shell_NotifyIcon(NIM_MODIFY, ref d);
        }

        /// <summary>The icon while a scan runs, with its ring turning or with a dot that stays still, or as it is.</summary>
        internal void Sign(bool on, bool moves)
        {
            moves &= on;
            if (moves && _turn != null) return;
            lock (_turns)
            {
                _turn?.Dispose();
                _turn = moves ? new Timer(Turn, null, 0, Pace) : null;
                if (moves) return;
                if (on && _signed == IntPtr.Zero) _signed = ScanSign.On(_usual);
                Show(on && _signed != IntPtr.Zero ? _signed : _usual);
            }
        }

        /// <summary>The next picture of the ring. Away from the window's thread: each is a call to the taskbar, which answers when it has time.</summary>
        void Turn(object state)
        {
            if (!Monitor.TryEnter(_turns)) return;   // (the taskbar is still at the one before, or the scan just ended)
            try
            {
                if (_turn == null) return;
                ref var icon = ref _turned[_step % ScanSign.Steps];
                if (icon == IntPtr.Zero) icon = ScanSign.Turned(_usual, _step % ScanSign.Steps);
                if (icon == IntPtr.Zero) return;
                _step++;
                Show(icon);
            }
            finally { Monitor.Exit(_turns); }
        }

        void Show(IntPtr icon)
        {
            if (icon == _icon) return;
            _icon = icon;
            var d = Data(NIF_ICON);
            Shell_NotifyIcon(NIM_MODIFY, ref d);
        }

        /// <summary>A Windows notification from the icon (shown in the Action Center on Windows 10 and 11).</summary>
        public void Notify(string title, string text)
        {
            var d = Data(NIF_INFO);
            d.szInfoTitle = title.Length > 63 ? title.Substring(0, NameText.Whole(title, 63, -1)) : title;
            d.szInfo = text.Length > 255 ? text.Substring(0, NameText.Whole(text, 254, -1)) + "…" : text;
            d.dwInfoFlags = NIIF_USER | NIIF_LARGE_ICON;
            if (_large == IntPtr.Zero) _large = LoadAppIcon(11);
            d.hBalloonIcon = _large;   // (the small one, made large, was all steps)
            Shell_NotifyIcon(NIM_MODIFY, ref d);
        }

        /// <summary>The icon's window, which nobody sees, is the one in use: before a menu opens from the icon.</summary>
        public void ComeToFront() => SetForegroundWindow(_handle);

        void Add()
        {
            var d = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
            _added = Shell_NotifyIcon(NIM_ADD, ref d);
            d.uTimeoutOrVersion = NOTIFYICON_VERSION_4;
            Shell_NotifyIcon(NIM_SETVERSION, ref d);
        }

        NOTIFYICONDATA Data(int flags) => new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA)),
            hWnd = _handle,
            uID = 1,
            uFlags = flags,
            uCallbackMessage = WM_APP_TRAY,
            hIcon = _icon,
            szTip = _tip,
            szInfo = "",
            szInfoTitle = "",
        };

        IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == _taskbarCreated && _taskbarCreated != 0)
            {
                Add();   // Explorer restarted: the icon has to be added again
                return IntPtr.Zero;
            }
            if (msg != WM_APP_TRAY) return IntPtr.Zero;
            // version 4: the event is in the low word of lParam, the position (screen pixels) in wParam
            int ev = (int)((long)lParam & 0xFFFF);
            switch (ev)
            {
                case NIN_SELECT:
                case NIN_KEYSELECT:
                case WM_LBUTTONUP:
                case WM_LBUTTONDBLCLK:
                    Clicked?.Invoke();
                    break;
                case WM_CONTEXTMENU:
                    long w = (long)wParam;
                    MenuRequested?.Invoke(new Point((short)(w & 0xFFFF), (short)((w >> 16) & 0xFFFF)));
                    break;
                case WM_MOUSEMOVE:
                    Hovered?.Invoke();
                    break;
                case NIN_BALLOONUSERCLICK:
                    NotificationClicked?.Invoke();
                    break;
            }
            handled = true;
            return IntPtr.Zero;
        }

        /// <summary>The program's own icon as large as this screen has it.</summary>
        /// <param name="size">SM_CXSMICON (49) for the notification area, SM_CXICON (11) for a notification; its height is the next.</param>
        static IntPtr LoadAppIcon(int size)
        {
            IntPtr module = GetModuleHandle(null);
            int cx = GetSystemMetrics(size), cy = GetSystemMetrics(size + 1);
            try
            {
                foreach (int id in new[] { 32512, 1 })
                    if (LoadIconWithScaleDown(module, new IntPtr(id), cx, cy, out IntPtr h) == 0 && h != IntPtr.Zero) return h;
            }
            catch (EntryPointNotFoundException) { }   // an old common-controls library: the large icon below will do
            try { return System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName).Handle; }
            catch { return IntPtr.Zero; }
        }

        // About uses the largest image from the same Windows icon as the launcher.
        internal static System.Windows.Media.ImageSource AppPicture()
        {
            try
            {
                foreach (int id in new[] { 32512, 1 })
                {
                    if (LoadIconWithScaleDown(GetModuleHandle(null), new IntPtr(id), 256, 256, out var icon) != 0 || icon == IntPtr.Zero) continue;
                    try
                    {
                        return System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon, System.Windows.Int32Rect.Empty,
                            System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    }
                    finally { ScanSign.DestroyIcon(icon); }
                }
            }
            catch (EntryPointNotFoundException) { }
            return null;
        }

        public void Dispose()
        {
            Sign(false, false);
            if (_added)
            {
                var d = Data(0);
                Shell_NotifyIcon(NIM_DELETE, ref d);
                _added = false;
            }
            if (_signed != IntPtr.Zero) ScanSign.DestroyIcon(_signed);
            _signed = IntPtr.Zero;
            foreach (var icon in _turned) if (icon != IntPtr.Zero) ScanSign.DestroyIcon(icon);
            Array.Clear(_turned, 0, _turned.Length);
            _window.RemoveHook(Hook);
            _window.Dispose();
        }

        // ------------------------------------------------------------------ Windows

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NOTIFYICONDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public int uID;
            public int uFlags;
            public int uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public int dwState;
            public int dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public int uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public int dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(int message, ref NOTIFYICONDATA data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("comctl32.dll", CharSet = CharSet.Unicode)] static extern int LoadIconWithScaleDown(IntPtr instance, IntPtr name, int cx, int cy, out IntPtr icon);
    }
}
