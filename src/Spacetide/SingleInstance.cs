using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Interop;
using Spacetide.Core;
using Spacetide.UI;

namespace Spacetide
{
    [System.Security.SuppressUnmanagedCodeSecurity]
    internal sealed class SingleInstance : IDisposable
    {
        const int ShowWindow = 0x8001, CopyData = 0x004A;
        static readonly IntPtr MessageOnly = new IntPtr(-3);
        readonly string _name;
        Mutex _lifetime;
        HwndSource _receiver;

        internal SingleInstance()
        {
            using var user = WindowsIdentity.GetCurrent();
            _name = @"Local\Spacetide.Window." + user.User.Value;
            // a copy with a data folder of its own (SPACETIDE_DATA) opens beside the SpaceTide in use, not in its window
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPACETIDE_DATA")))
                _name += "." + AppData.Dir.ToUpperInvariant().GetHashCode().ToString("X8");
        }

        /// <summary>A copy is open already: this one will only show its window.</summary>
        internal static bool IsOpen
        {
            get
            {
                try
                {
                    if (!Mutex.TryOpenExisting(new SingleInstance()._name, out var other)) return false;
                    other.Dispose();
                }
                catch (UnauthorizedAccessException) { }   // it runs as administrator
                return true;
            }
        }

        /// <summary>The claim belongs to the thread that makes it.  A program that was ended while a drive does not answer is kept
        /// by Windows until it does, with all it has open: its thread is gone, and so is its claim.</summary>
        internal static Mutex TryClaim(string name)
        {
            try
            {
                var mutex = new Mutex(true, name, out bool first);
                if (first) return mutex;
                try { if (mutex.WaitOne(0)) mutex.ReleaseMutex(); }   // (an older version runs, which only has it open)
                catch (AbandonedMutexException) { return mutex; }
                mutex.Dispose();
            }
            catch (UnauthorizedAccessException) { } // An elevated owner can deny write access to its mutex.
            return null;
        }

        internal bool Claim() => (_lifetime ??= TryClaim(_name)) != null;

        // Only the elected process creates a window or tray icon. Windows drops its claim even after a crash.
        internal bool StartOrActivate(string[] args, bool tray, string explorerItem = null)
        {
            var wait = Stopwatch.StartNew();
            while (!Claim())
            {
                if (tray) return false;
                var window = FindWindowEx(MessageOnly, IntPtr.Zero, null, _name);
                if (window != IntPtr.Zero)
                {
                    GetWindowThreadProcessId(window, out int pid);
                    AllowSetForegroundWindow(pid);
                    string scan = explorerItem ?? MainWindow.ScanArgument(args);
                    if (string.IsNullOrEmpty(scan))
                    {
                        if (PostMessage(window, ShowWindow, ShellIntegration.ReviewBin(args) ? BinTag : IntPtr.Zero, IntPtr.Zero)) return false;
                    }
                    else if (ForwardScan(window, scan, args, explorerItem != null)) return false;
                }
                if (wait.Elapsed > TimeSpan.FromSeconds(30))
                    throw new TimeoutException("SpaceTide is already starting. Try opening it again in a moment.");
                Thread.Sleep(40); // The owner is still starting, changing privileges, or finishing shutdown.
            }
            return true;
        }

        static bool ForwardScan(IntPtr window, string scan, string[] args, bool item)
        {
            // Resolve relative folders in the launching process's working directory.
            string target = item ? scan : ScanSet.Canonical(scan);
            if (target.Length == 0) throw new ArgumentException("The scan location is invalid.");
            var data = new ScanData { Tag = item ? ItemTag : IntPtr.Zero, Bytes = target.Length * 2, Path = target };
            var sent = SendMessageTimeout(window, CopyData, IntPtr.Zero, ref data, 2, 5000, out var accepted);
            if (sent != IntPtr.Zero) return accepted != IntPtr.Zero;
            int error = Marshal.GetLastWin32Error();
            if (error == 1400) return false; // The previous window closed during the handoff.
            if (error == 5)
            {
                // Windows blocks paths sent to an elevated window. Only the plain show message crosses that boundary.
                PostMessage(window, ShowWindow, IntPtr.Zero, IntPtr.Zero);
                if (!Array.Exists(args, a => a.Equals("--no-elevate", StringComparison.OrdinalIgnoreCase)) &&
                    !Elevation.IsAdministrator && Elevation.RelaunchElevated((item ? ShellIntegration.FileArg + " " : "--scan ") + MainWindow.QuoteArg(target))) return true;
                throw new InvalidOperationException("Open the folder from the running SpaceTide window to scan it.");
            }
            throw new InvalidOperationException("The running SpaceTide window could not accept the scan. Try again when it responds.");
        }

        const string MoreName = "SpaceTide.Window.1";   // (Setup asks it too: installer/Spacetide.iss)
        const int AsksWork = 0x8002;
        static HwndSource _answers;

        /// <summary>One more window (--window) tells whether it works on something: an update closes all of them.</summary>
        internal static void AnswerWork(Func<bool> works)
        {
            _answers?.Dispose();
            _answers = new HwndSource(new HwndSourceParameters(MoreName) { ParentWindow = MessageOnly, WindowStyle = 0 });
            _answers.AddHook((IntPtr window, int message, IntPtr sender, IntPtr data, ref bool handled) =>
            {
                if (message != AsksWork) return IntPtr.Zero;
                handled = true;
                return new IntPtr(works() ? 1 : 2);
            });
            ChangeWindowMessageFilterEx(_answers.Handle, AsksWork, 1, IntPtr.Zero);
        }

        /// <summary>Another window of SpaceTide works on something, or does not say.</summary>
        internal static bool MoreWorks
        {
            get
            {
                for (var window = FindWindowEx(MessageOnly, IntPtr.Zero, null, MoreName); window != IntPtr.Zero; window = FindWindowEx(MessageOnly, window, null, MoreName))
                    if ((SendMessageTimeout(window, AsksWork, IntPtr.Zero, IntPtr.Zero, 2, 1000, out var answer) == IntPtr.Zero || answer != new IntPtr(2)) && IsWindow(window)) return true;
                return false;
            }
        }

        internal void Listen()
        {
            _receiver = new HwndSource(new HwndSourceParameters(_name) { ParentWindow = MessageOnly, WindowStyle = 0 });
            _receiver.AddHook(Receive);
            ChangeWindowMessageFilterEx(_receiver.Handle, ShowWindow, 1, IntPtr.Zero);
        }

        static readonly IntPtr ItemTag = new IntPtr(0x535449);
        static readonly IntPtr BinTag = new IntPtr(0x535442);
        IntPtr Receive(IntPtr window, int message, IntPtr sender, IntPtr data, ref bool handled)
        {
            if (message != ShowWindow && message != CopyData) return IntPtr.Zero;
            handled = true;
            if (BackgroundTasks.Exiting) return IntPtr.Zero;
#if HOSTED_DESKTOP || TESTS
            // Like ShowWindow, this brings a window forward. No file name or consent crosses the message boundary.
            if (message == ShowWindow && sender == BinTag && data == IntPtr.Zero)
            {
                _receiver.Dispatcher.BeginInvoke(new Action(() => BackgroundTasks.ShowMain(reviewBin: true)));
                return new IntPtr(1);
            }
#endif
            string target = null;
            if (message == CopyData)
            {
                if (data == IntPtr.Zero) return IntPtr.Zero;
                var scan = Marshal.PtrToStructure<ReceivedData>(data);
                if (scan.Path == IntPtr.Zero || scan.Bytes <= 0 || scan.Bytes > 65534 || (scan.Bytes & 1) != 0) return IntPtr.Zero;
                target = Marshal.PtrToStringUni(scan.Path, scan.Bytes / 2);
                if (target.IndexOf('\0') >= 0) return IntPtr.Zero;
                if (scan.Tag == ItemTag)
                {
                    string item = ShellIntegration.TransferPath(target);
                    if (item == null) return IntPtr.Zero;
                    _receiver.Dispatcher.BeginInvoke(new Action(() => BackgroundTasks.ShowMain(explorerItem: item)));
                    return new IntPtr(1);
                }
                if (scan.Tag != IntPtr.Zero) return IntPtr.Zero;
            }
            _receiver.Dispatcher.BeginInvoke(new Action(() => BackgroundTasks.ShowMain(scanTarget: target)));
            return new IntPtr(1);
        }

        public void Dispose()
        {
            _receiver?.Dispose();
            _lifetime?.Dispose();
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ScanData { public IntPtr Tag; public int Bytes; [MarshalAs(UnmanagedType.LPWStr)] public string Path; }
        [StructLayout(LayoutKind.Sequential)]
        struct ReceivedData { public IntPtr Tag; public int Bytes; public IntPtr Path; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr window, int message, uint action, IntPtr change);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr wParam, ref ScanData data, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
    }
}
