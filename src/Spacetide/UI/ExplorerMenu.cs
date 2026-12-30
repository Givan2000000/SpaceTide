using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core;

namespace Spacetide.UI
{
    // Shell extensions can block, crash or run code in their host. Start a short-lived copy of this
    // executable at desktop privileges only when requested. No file names go on its command line.
    [System.Security.SuppressUnmanagedCodeSecurity]
    internal static class ExplorerMenu
    {
        internal const string Switch = "--windows-menu";
        const string Prefix = "SpaceTide-menu-";

        // The pipe of the menu opened last. Closing it closes that menu (see Open), so menus never pile up.
        static NamedPipeServerStream _last;

        /// <summary>Where a menu opened on the screen: the pointer when the mouse opened it, else its corner.</summary>
        internal static (int X, int Y)? Where(System.Windows.Controls.ContextMenu menu)
        {
            if (System.Windows.Input.InputManager.Current.MostRecentInputDevice is System.Windows.Input.MouseDevice && GetCursorPos(out var at))
                return (at.X, at.Y);
            if (PresentationSource.FromVisual(menu) == null) return null;
            var corner = menu.PointToScreen(new System.Windows.Point(Reading.FromRight ? menu.ActualWidth : 0, 0));   // the left one
            return ((int)Math.Round(corner.X), (int)Math.Round(corner.Y));
        }

        /// <summary>Opens the Windows menu for the paths at <paramref name="where"/>, the place SpaceTide's own menu opened
        /// (the pointer when not given), in place of any Windows menu still open.</summary>
        internal static void Show(MainWindow main, string[] paths, (int X, int Y)? where = null)
        {
            if (App.Unattended || paths.Length == 0) return;
            _ = Start(main, paths, where);
        }

        /// <summary>Show, also in a check (which runs unattended). Reports a failure in the window, never throws.</summary>
        internal static async Task Start(MainWindow main, string[] paths, (int X, int Y)? where)
        {
            _last?.Dispose();
            _last = null;
            NamedPipeServerStream pipe = null;
            try
            {
                Point at;
                if (where is (int x, int y)) at = new Point { X = x, Y = y };
                else if (!GetCursorPos(out at)) throw new Win32Exception();
                string id = Guid.NewGuid().ToString("N");
                pipe = new NamedPipeServerStream(Prefix + id, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                var connected = pipe.WaitForConnectionAsync();
                string exe = ShellIntegration.ExePath;
                string args = Switch + " " + id;
                if (Elevation.IsAdministrator) ShellOps.StartFromDesktop(exe, args);
                else Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false })?.Dispose();
                if (await Task.WhenAny(connected, Task.Delay(8000)) != connected)
                    throw new IOException(Words.Get("The desktop did not open the menu. Try starting SpaceTide without administrator rights."));
                await connected;
                // Started by the desktop (as administrator), the menu may not come to the front on its own, and a menu
                // that is not in front stays open when the pointer goes elsewhere.
                if (GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint host)) AllowSetForegroundWindow(host);
                var sent = pipe;
                await Task.Run(() =>
                {
                    using var writer = new BinaryWriter(sent, System.Text.Encoding.Unicode, true);
                    writer.Write(at.X);
                    writer.Write(at.Y);
                    writer.Write(paths.Length);
                    foreach (var path in paths) writer.Write(path);
                });
                _last?.Dispose();
                _last = pipe;
                pipe = null;
            }
            catch (Exception ex)
            {
                if (!main.IsClosed) main.Toast(Words.Get("Could not open the File Explorer menu.") + " " + CopyStatus.Sentence(ex.GetBaseException().Message), kind: NoteKind.Failure);
            }
            finally { pipe?.Dispose(); }
        }

        internal static int Host(string[] args)
        {
            if (args.Length != 2 || !Guid.TryParseExact(args[1], "N", out _) || Elevation.IsAdministrator) return 1;
            NamedPipeClientStream pipe = null;
            try
            {
                Point at;
                string[] paths;
                pipe = new NamedPipeClientStream(".", Prefix + args[1], PipeDirection.In, PipeOptions.None,
                    System.Security.Principal.TokenImpersonationLevel.Anonymous);
                pipe.Connect(3000);
                using (var reader = new BinaryReader(pipe, System.Text.Encoding.Unicode, true))
                {
                    at = new Point { X = reader.ReadInt32(), Y = reader.ReadInt32() };
                    int count = reader.ReadInt32();
                    if (count < 1 || count > 65535) throw new IOException(Words.Get("Select up to 65,535 items at a time."));
                    paths = new string[count];
                    for (int i = 0; i < paths.Length; i++) paths[i] = reader.ReadString();
                }
                Open(paths, at, pipe);
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(TextRuns.Boxed(Words.Get("Windows couldn't show commands for this selection. Try files in one folder.") + "\n\n" + CopyStatus.Sentence(ex.Message)),
                    "SpaceTide", MessageBoxButton.OK, MessageBoxImage.Information);
                return 1;
            }
            finally { pipe?.Dispose(); }
        }

        static void Open(string[] paths, Point at, Stream asked)
        {
            var ids = new IntPtr[paths.Length];
            IShellItemArray items = null;
            IContextMenu commands = null;
            IntPtr menu = IntPtr.Zero;
            try
            {
                for (int i = 0; i < ids.Length; i++)
                    Marshal.ThrowExceptionForHR(SHParseDisplayName(paths[i], IntPtr.Zero, out ids[i], 0, out _));
                Marshal.ThrowExceptionForHR(SHCreateShellItemArrayFromIDLists((uint)ids.Length, ids, out items));
                var ui = new Guid("3981E225-F559-11D3-8E3A-00C04F6837D5");
                var iid = typeof(IContextMenu).GUID;
                items.BindToHandler(IntPtr.Zero, ref ui, ref iid, out commands);
                menu = CreatePopupMenu();
                if (menu == IntPtr.Zero) throw new Win32Exception();
                int count = commands.QueryContextMenu(menu, 0, 1, 0x7fff, 0);
                Marshal.ThrowExceptionForHR(count);
                if (count == 0) throw new IOException(Words.Get("No commands are available for these items."));
                using var window = new HwndSource(new HwndSourceParameters("SpaceTide", 1, 1)
                {
                    WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80, PositionX = at.X, PositionY = at.Y
                });
                var three = commands as IContextMenu3;
                var two = commands as IContextMenu2;
                IntPtr Forward(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
                {
                    if (msg == 0x117 || msg == 0x2b || msg == 0x2c || msg == 0x120)
                    {
                        if (three != null && three.HandleMenuMsg2(msg, w, l, out var value) == 0)
                        { handled = true; return value; }
                        if (two != null && msg != 0x120) handled = two.HandleMenuMsg(msg, w, l) == 0;
                    }
                    return IntPtr.Zero;
                }
                window.AddHook(Forward);
                // SpaceTide closes its end when it opens another menu or closes: this menu closes then too.
                var owner = window.Handle;
                new System.Threading.Thread(() =>
                {
                    try { while (asked.Read(new byte[1], 0, 1) > 0) { } }
                    catch (IOException) { }
                    catch (ObjectDisposedException) { }
                    PostMessage(owner, 0x1F, IntPtr.Zero, IntPtr.Zero); // WM_CANCELMODE ends the menu
                }) { IsBackground = true }.Start();
                ShowWindow(window.Handle, 5);
                SetForegroundWindow(window.Handle);
                int command = TrackPopupMenuEx(menu, 0x102, at.X, at.Y, window.Handle, IntPtr.Zero);
                if (command > 0 && command <= count)
                {
                    // Pass the offset the user picked. Never guess a verb or invoke a default on cancellation.
                    var invoke = new InvokeInfo { Size = Marshal.SizeOf<InvokeInfo>(), Mask = 0x100,
                        Owner = window.Handle, Verb = new IntPtr(command - 1), Show = 1 };
                    commands.InvokeCommand(ref invoke);
                    Linger(window.Handle);
                }
            }
            finally
            {
                if (menu != IntPtr.Zero) DestroyMenu(menu);
                if (commands != null) Marshal.ReleaseComObject(commands);
                if (items != null) Marshal.ReleaseComObject(items);
                foreach (var id in ids) if (id != IntPtr.Zero) Marshal.FreeCoTaskMem(id);
            }
        }

        /// <summary>
        /// Properties and other commands open their windows on threads of this process, and Copy and Cut leave the files
        /// on the clipboard with it: stay while such a window is open (or one may still come), then hand the clipboard to
        /// Windows, so that nothing they started ends with this process.
        /// </summary>
        static void Linger(IntPtr own)
        {
            uint me = GetCurrentProcessId();
            bool Shown()
            {
                bool found = false;
                EnumWindows((hwnd, _) =>
                {
                    if (hwnd == own || !IsWindowVisible(hwnd) || GetWindowThreadProcessId(hwnd, out uint pid) == 0 || pid != me) return true;
                    found = true;
                    return false;
                }, IntPtr.Zero);
                return found;
            }
            var frame = new DispatcherFrame();
            var clock = Stopwatch.StartNew();
            bool seen = false;
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (s, e) =>
            {
                if (Shown()) seen = true;
                else if (seen || clock.ElapsedMilliseconds > 5000) frame.Continue = false;
            }, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame);
            timer.Stop();
            var clipboard = GetClipboardOwner();
            if (clipboard != IntPtr.Zero && GetWindowThreadProcessId(clipboard, out uint holder) != 0 && holder == me) OleFlushClipboard();
        }

        delegate bool WindowProc(IntPtr hwnd, IntPtr data);

        [StructLayout(LayoutKind.Sequential)]
        struct Point { internal int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        struct InvokeInfo
        {
            internal int Size, Mask;
            internal IntPtr Owner, Verb, Parameters, Directory;
            internal int Show, HotKey;
            internal IntPtr Icon;
        }

        [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemArray
        {
            void BindToHandler(IntPtr bind, ref Guid handler, ref Guid iid, out IContextMenu menu);
        }

        [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu
        {
            [PreserveSig] int QueryContextMenu(IntPtr menu, int index, int first, int last, int flags);
            void InvokeCommand(ref InvokeInfo info);
        }

        [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu2
        {
            void Query(); void Invoke(); void GetString();
            [PreserveSig] int HandleMenuMsg(int msg, IntPtr w, IntPtr l);
        }

        [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IContextMenu3
        {
            void Query(); void Invoke(); void GetString(); void Handle();
            [PreserveSig] int HandleMenuMsg2(int msg, IntPtr w, IntPtr l, out IntPtr result);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SHParseDisplayName(string path, IntPtr context, out IntPtr id, int flags, out int attributes);
        [DllImport("shell32.dll", ExactSpelling = true)]
        static extern int SHCreateShellItemArrayFromIDLists(uint count, IntPtr[] ids, out IShellItemArray items);
        [DllImport("user32.dll", SetLastError = true)] static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr menu, int flags, int x, int y, IntPtr hwnd, IntPtr rect);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint process);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowProc each, IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        [DllImport("ole32.dll")] static extern int OleFlushClipboard();
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint process);
    }
}
