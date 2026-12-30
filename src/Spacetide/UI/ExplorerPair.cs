using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>Two folders in File Explorer, their windows side by side on the screen SpaceTide is on.</summary>
    [System.Security.SuppressUnmanagedCodeSecurity]
    internal static class ExplorerPair
    {
        internal static async void Open(string left, string right, Window near)
        {
            var area = AreaOf(near);
            if (Reading.Flow == FlowDirection.RightToLeft) (left, right) = (right, left);
            var had = await Task.Run(Windows);
            Actions.OpenFolder(left);
            Actions.OpenFolder(right);
            for (int i = 0; i < 40; i++)   // (File Explorer takes its time; where it opens tabs in place of windows they stay as they are)
            {
                await Task.Delay(100);
                var fresh = (await Task.Run(Windows)).Where(window => had.All(old => old.Handle != window.Handle)).ToList();
                var one = fresh.Find(window => Is(window.Folder, left)).Handle;
                var other = fresh.Find(window => window.Handle != one && Is(window.Folder, right)).Handle;
                if (one == IntPtr.Zero || other == IntPtr.Zero) continue;
                Place(one, other, area);
                return;
            }
        }

        static bool Is(string folder, string asked) => folder != null && string.Equals(folder.TrimEnd('\\'), asked.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        /// <summary>The windows of File Explorer, each with the folder it shows.</summary>
        internal static List<(IntPtr Handle, string Folder)> Windows()
        {
            var all = new List<(IntPtr, string)>();
            try
            {
                var windows = Call(Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)), "Windows");
                int count = (int)Get(windows, "Count");
                for (int i = 0; i < count; i++)
                    try
                    {
                        var window = Call(windows, "Item", i);
                        if (window != null) all.Add((new IntPtr(Convert.ToInt64(Get(window, "HWND"))), (string)Get(Get(Get(Get(window, "Document"), "Folder"), "Self"), "Path")));
                    }
                    catch (Exception ex) when (ex is COMException or TargetInvocationException or InvalidCastException or NullReferenceException) { }   // (one that opens or closes just now)
            }
            catch (Exception ex) when (ex is COMException or TargetInvocationException) { }
            return all;
        }

        internal static void Place(IntPtr one, IntPtr other, Int32Rect area)
        {
            int half = area.Width / 2;
            Put(one, area.X, area.Y, half, area.Height);
            Put(other, area.X + half, area.Y, area.Width - half, area.Height);
        }

        // What is seen of a window is a little smaller than the window.
        static void Put(IntPtr window, int x, int y, int width, int height)
        {
            if (IsZoomed(window) || IsIconic(window)) ShowWindow(window, 4 /* as it was before, without the keyboard */);
            var (left, top, right, bottom) = (0, 0, 0, 0);
            if (GetWindowRect(window, out var whole) && DwmGetWindowAttribute(window, 9 /* what is seen */, out var seen, Marshal.SizeOf<Edges>()) == 0)
                (left, top, right, bottom) = (seen.Left - whole.Left, seen.Top - whole.Top, whole.Right - seen.Right, whole.Bottom - seen.Bottom);
            SetWindowPos(window, IntPtr.Zero, x - left, y - top, width + left + right, height + top + bottom, 0x0004 /* keep the order */ | 0x0010 /* do not activate */ | 0x4000 /* do not wait for it */);
        }

        static Int32Rect AreaOf(Window near)
        {
            var info = new Monitor { Size = Marshal.SizeOf<Monitor>() };
            GetMonitorInfo(MonitorFromWindow(near == null ? IntPtr.Zero : new WindowInteropHelper(near).Handle, 1 /* else the main one */), ref info);
            return new Int32Rect(info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top);
        }

        static object Get(object self, string name) => self.GetType().InvokeMember(name, BindingFlags.GetProperty, null, self, null);
        static object Call(object self, string name, params object[] args) => self.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, self, args);

        [StructLayout(LayoutKind.Sequential)] struct Edges { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct Monitor { public int Size; public Edges All, Work; public int Flags; }

        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Edges edges);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, uint otherwise);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref Monitor info);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Edges edges, int size);
    }
}
