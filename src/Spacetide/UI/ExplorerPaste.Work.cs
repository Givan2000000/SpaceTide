using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Spacetide.Core;

namespace Spacetide.UI
{
    internal sealed partial class ExplorerPaste
    {
        // Keep the listener's message pump free while the first clipboard update
        // loads WPF. Only the worker touches the chooser, COM or clipboard data.
        readonly object _gate = new object();
        bool _workerStarted;
        IntPtr _worker;
        Action _pending;

        void Later(Action action)
        {
            lock (_gate)
            {
                if (!_workerStarted)
                {
                    var thread = new Thread(Work) { IsBackground = true };
                    thread.SetApartmentState(ApartmentState.STA);
                    thread.Start();
                    _workerStarted = true;
                }
                // A paste can arrive while the worker is still starting. Dispatch
                // it after the warm-up, on the same apartment as the question.
                if (_worker != IntPtr.Zero && _pending == null && !PostMessage(_worker, Pending, IntPtr.Zero, IntPtr.Zero))
                    throw new Win32Exception();
                _pending += action;
            }
        }

        void Work()
        {
            void Failure(Exception ex)
            {
                Failed(ex);
                End(2);
            }

            IntPtr Dispatch(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
            {
                if (msg == Pending)
                {
                    handled = true;
                    Action next;
                    lock (_gate)
                    {
                        next = _pending;
                        _pending = null;
                    }
                    next?.Invoke();
                }
                return IntPtr.Zero;
            }

            try
            {
                using var window = new MessageWindow("SpaceTide.PasteWork", "", Dispatch, Failure);
                lock (_gate) _worker = window.Handle;
                if (!PostMessage(window.Handle, Pending, IntPtr.Zero, IntPtr.Zero)) throw new Win32Exception();
                Loop();
            }
            catch (Exception ex) { Failure(ex); }
        }

        // A title is only a way to find candidates. Confirm which copy owns
        // the window before relying on its presence or asking it to exit.
        internal static IntPtr ListenerWindow(string exe, string title, bool legacy = false)
        {
            IntPtr window = IntPtr.Zero;
            // The first previews used WPF's per-window class names. Only when
            // retiring a verified older package may the class be a WPF wrapper.
            while ((window = FindWindowEx(new IntPtr(-3), window, legacy ? null : ListenerClass, title)) != IntPtr.Zero)
            {
                if (legacy)
                {
                    string kind = Class(window);
                    if (kind != ListenerClass && !kind.StartsWith("HwndWrapper[", StringComparison.Ordinal)) continue;
                }
                if (GetWindowThreadProcessId(window, out uint pid) == 0) continue;
                var process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
                if (process == IntPtr.Zero) continue;
                try
                {
                    int length = exe.Length + 1;
                    var name = new StringBuilder(length);
                    if (QueryFullProcessImageName(process, 0, name, ref length) &&
                        string.Equals(name.ToString(), exe, StringComparison.OrdinalIgnoreCase)) return window;
                }
                finally { Native.CloseHandle(process); }
            }
            return IntPtr.Zero;
        }

        /// <param name="mine">... and is the one of the account this program runs as.</param>
        internal static bool StandardDesktop(bool mine = false)
        {
            if (GetWindowThreadProcessId(GetShellWindow(), out uint pid) == 0) return false;
            var process = OpenProcess(0x1000, false, pid);
            if (process == IntPtr.Zero) return false;
            try
            {
                if (!Native.OpenProcessToken(process, Native.TOKEN_QUERY | (mine ? 2u : 0), out var token)) return false;   // (TOKEN_DUPLICATE)
                try
                {
                    if (!GetTokenInformation(token, 20, out int elevated, sizeof(int), out _) || elevated != 0) return false;
                    if (!mine) return true;
                    using var desktop = new WindowsIdentity(token);
                    using var me = WindowsIdentity.GetCurrent();
                    return desktop.User == me.User;
                }
                finally { Native.CloseHandle(token); }
            }
            finally { Native.CloseHandle(process); }
        }

        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint rights, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);
        [DllImport("advapi32.dll")]
        static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int size, out int read);
    }
}
