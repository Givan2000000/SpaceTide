using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Spacetide.Core;

namespace Spacetide.UI
{
    [System.Security.SuppressUnmanagedCodeSecurity]
    internal sealed class ExplorerFolder
    {
        internal string Path { get; }

        internal ExplorerFolder(string path) => Path = path;

        static object Get(object self, string name) =>
            self.GetType().InvokeMember(name, BindingFlags.GetProperty, null, self, null);
        static object Call(object self, string name, params object[] args) =>
            self.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, self, args);
        static object Shell() => Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true));

        // Tabs share a top-level HWND. Match the focused SHELLDLL_DefView itself and
        // read its filesystem path, never a window title, address bar or selected child.
        internal static ExplorerFolder Resolve(IntPtr view)
        {
            if (GetWindowThreadProcessId(view, out uint process) == 0) return null;
            if (GetWindowThreadProcessId(GetShellWindow(), out uint shell) != 0 &&
                shell == process && IsDesktop(view))
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                return string.IsNullOrEmpty(desktop) ? null : new ExplorerFolder(desktop);
            }

            var windows = Call(Shell(), "Windows");
            int count = (int)Get(windows, "Count");
            for (int i = 0; i < count; i++)
            {
                try
                {
                    var window = Call(windows, "Item", i);
                    if (!(window is IServiceProvider provider)) continue;
                    var service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
                    Guid iid = typeof(IShellBrowser).GUID;
                    provider.QueryService(ref service, ref iid, out var browser);
                    browser.QueryActiveShellView(out var active);
                    active.GetWindow(out var handle);
                    if (handle != view) continue;
                    var item = Get(Get(Get(window, "Document"), "Folder"), "Self");
                    if (!(bool)Get(item, "IsFileSystem")) return null;
                    return FromView((string)Get(item, "Path"));
                }
                catch (Exception ex) when (ex is COMException || ex is TargetInvocationException || ex is InvalidCastException) { }
            }
            return null;
        }

        // Explorer presents archives as file system views too. Only accept
        // directories, regardless of their name or extension.
        internal static ExplorerFolder FromView(string input)
        {
            string path = ShellIntegration.TransferPath(input, destination: true);
            return path != null && System.IO.Directory.Exists(path) ? new ExplorerFolder(path) : null;
        }

        // The listener never elevates a worker. If the destination refuses new
        // files, let the user explicitly choose Explorer's own permission prompt.
        internal bool AccessDenied()
        {
            if (Path.Length < 3 || Path[1] != ':' || Native.GetDriveTypeW(Path.Substring(0, 3)) != 3) return false;
            const uint addFile = 2;
            using var folder = Native.CreateFileW(Path, addFile, Native.FILE_SHARE_ALL,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
            return folder.IsInvalid && Marshal.GetLastWin32Error() == 5;
        }

        static bool IsDesktop(IntPtr view)
        {
            if (view == FindWindowEx(GetShellWindow(), IntPtr.Zero, "SHELLDLL_DefView", null)) return true;
            for (IntPtr worker = IntPtr.Zero;
                (worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero;)
                if (FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) == view) return true;
            return false;
        }

        // Return the verb to the original Explorer folder, including its shell
        // integrations. Never synthesize a keystroke in whichever window has focus.
        internal void Paste(uint sequence)
        {
            // Resolve in the listener process. Invoking the live view's COM proxy
            // would run Paste in explorer.exe and route it right back to us.
            var folder = Call(Shell(), "NameSpace", Path);
            object item = folder == null ? null : Get(folder, "Self");
            if (item == null || !string.Equals(Path, ShellIntegration.TransferPath((string)Get(item, "Path"), true),
                StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(Words.Get("Use Paste in File Explorer for this location."));
            ExplorerPaste.Check(sequence);
            Call(item, "InvokeVerb", "paste");
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServiceProvider
        {
            void QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellBrowser browser);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellBrowser
        {
            void GetWindow(); void ContextSensitiveHelp(); void InsertMenusSB(); void SetMenuSB(); void RemoveMenusSB();
            void SetStatusTextSB(); void EnableModelessSB(); void TranslateAcceleratorSB(); void BrowseObject();
            void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
            void QueryActiveShellView(out IShellView view);
        }

        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellView { void GetWindow(out IntPtr hwnd); }

        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string name);
    }
}
