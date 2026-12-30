using System;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spacetide.Cli
{
    static class TestDesktop
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
        [DllImport("user32.dll")] internal static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool SetThreadDesktop(IntPtr desktop);

        // The tray check opens real alerts and a full-screen window. Start WPF on a desktop
        // nobody sees. If Windows refuses, stop before the first window can open.
        internal static int RunTrayTest(Func<int> start)
        {
            string name = "SpaceTideTrayTest-" + Guid.NewGuid().ToString("N");
            IntPtr desktop = CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
            if (desktop == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try
            {
                int code = 1;
                ExceptionDispatchInfo failure = null;
                var ui = new Thread(() =>
                {
                    try
                    {
                        if (!SetThreadDesktop(desktop)) throw new System.ComponentModel.Win32Exception();
                        code = start();
                    }
                    catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
                });
                ui.SetApartmentState(ApartmentState.STA);
                ui.Start();
                ui.Join();
                failure?.Throw();
                return code;
            }
            finally { CloseDesktop(desktop); }
        }
    }
}
