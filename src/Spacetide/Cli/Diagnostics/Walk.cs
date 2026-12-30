using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Spacetide.Cli
{
    /// <summary>
    /// --walk &lt;folder&gt;: the program as it is, for a tester on a desktop nobody sees.  Clicks, keys and the wheel come as window
    /// messages from another program; Windows only counts those of real devices, so where the pointer is and what is held
    /// down is taken from the messages.  A file &lt;name&gt;.want in the folder asks for a picture of all its windows, &lt;name&gt;.png; end.want ends it.
    /// It starts no other program: one would open on the screen of whoever is at the PC, or fail there with an error box of
    /// Windows.  What it would have started is a line in held.log.
    /// </summary>
    static class Walk
    {
        [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] keys);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Spot at);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Box box);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint which);
        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr window);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll")] static extern bool VirtualProtect(IntPtr at, UIntPtr bytes, uint protect, out uint was);
        [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }

        delegate int CursorPosition(IntPtr at);
        static readonly CursorPosition Answer = at => { Marshal.WriteInt32(at, _at.X); Marshal.WriteInt32(at, 4, _at.Y); return 1; };
        static Spot _at;
        static DispatcherTimer _timer;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string name);
        [DllImport("kernel32.dll")] static extern void SetLastError(int error);
        delegate int OpenAny(IntPtr info);
        delegate int StartAny(IntPtr program, IntPtr command, IntPtr a, IntPtr b, int inherit, uint flags, IntPtr variables, IntPtr folder, IntPtr startup, IntPtr made);
        static string _held;
        static void Note(string what) { try { File.AppendAllText(_held, what + Environment.NewLine); } catch (IOException) { } }
        // (SHELLEXECUTEINFO: the verb at 24, the file at 32, its arguments at 40; it says that it was opened)
        static readonly OpenAny Opened = info =>
        {
            string Text(int at) => Marshal.PtrToStringUni(Marshal.ReadIntPtr(info, at));
            Note("open: " + string.Join(" ", new[] { Text(24), Text(32), Text(40) }.Where(part => !string.IsNullOrEmpty(part))));
            return 1;
        };
        static readonly StartAny Started = (program, command, a, b, inherit, flags, variables, folder, startup, made) =>
        {
            Note("start: " + (Marshal.PtrToStringUni(command) ?? Marshal.PtrToStringUni(program)));
            SetLastError(5);
            return 0;
        };

        static void Instead(string module, string function, Delegate answer)
        {
            var jump = new byte[] { 0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0xE0 };
            BitConverter.GetBytes(Marshal.GetFunctionPointerForDelegate(answer).ToInt64()).CopyTo(jump, 2);
            IntPtr real = GetProcAddress(LoadLibrary(module), function);
            if (!Answered.ContainsKey(real))
            {
                var was = new byte[jump.Length];
                Marshal.Copy(real, was, 0, was.Length);
                Answered.Add(real, was);
            }
            Write(real, function, jump);
        }
        static readonly Dictionary<IntPtr, byte[]> Answered = new Dictionary<IntPtr, byte[]>();   // the functions .NET answers here, as they were

        static void Instead(string module, string function, byte[] code) => Write(GetProcAddress(LoadLibrary(module), function), function, code);

        /// <summary>The last window is gone: nothing of Windows leads here any more, for .NET ends before the program does (OneWindowAfterNet).
        /// What is answered in machine code stays.</summary>
        internal static void GiveBack()
        {
            if (_made != IntPtr.Zero) UnhookWindowsHookEx(_made);
            _made = IntPtr.Zero;
            foreach (var held in Answered) Write(held.Key, "A function of Windows", held.Value);
            Answered.Clear();
        }
        static IntPtr _made;   // (the hook Made)
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);

        static void Write(IntPtr real, string function, byte[] code)
        {
            if (!VirtualProtect(real, (UIntPtr)code.Length, 0x40, out uint was)) throw new InvalidOperationException(function + " could not be held");
            Marshal.Copy(code, 0, real, code.Length);
            VirtualProtect(real, (UIntPtr)code.Length, was, out _);
        }

        /// <summary>The pointer is where it was last seen: Windows says nothing of it on a desktop that is not on the screen, and no menu can be used without.</summary>
        internal static void PointerAnswers()
        {
            Instead("user32.dll", "GetCursorPos", Answer);
            Instead("user32.dll", "GetAsyncKeyState", Pressed);
            Instead("user32.dll", "GetMessagePos", Sent);
            Instead("user32.dll", "WindowFromPoint", Over);
        }

        // Which window is under the pointer. Checks that run side by side all open at the same place off the screen, so that one lies over the
        // others - and WPF leaves out what the mouse tells a covered window. Where the front one there is of another program, it is the front
        // one of this program that counts: the pointer is this program's own as well.
        delegate IntPtr WindowAt(Spot at);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPhysicalPoint(Spot at);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetStyle(IntPtr window, int which);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        static bool Own(IntPtr window) => GetWindowThreadProcessId(window, out uint process) != 0 && process == GetCurrentProcessId();
        static readonly WindowAt Over = at =>
        {
            IntPtr front = WindowFromPhysicalPoint(at);
            if (Own(front)) return front;
            for (IntPtr h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2))
                if (Own(h) && IsWindowVisible(h) && IsWindowEnabled(h) && (GetStyle(h, -20) & 0x20 /* WS_EX_TRANSPARENT */) == 0 && GetWindowRect(h, out var box) &&
                    at.X >= box.Left && at.X < box.Right && at.Y >= box.Top && at.Y < box.Bottom) return h;
            return front;
        };

        delegate int SentFrom();
        static Spot _sent;   // where the pointer was with the last message read
        static readonly SentFrom Sent = () => (_sent.X & 0xFFFF) | (_sent.Y << 16);
        delegate short KeyDown(int key);
        static int _pressed = -1;   // (as the messages say, unless a check says it)
        static readonly KeyDown Pressed = key => (short)((key == 1 && _pressed >= 0 ? _pressed == 1 : key < 256 && Keys[key & 255] >= 0x80) ? -0x8000 : 0);
        static byte[] Keys { get { var keys = new byte[256]; GetKeyboardState(keys); return keys; } }

        /// <summary>For a check of quick hands: where the pointer is by now and whether the button is held, whatever messages still wait to be read.</summary>
        internal static void Now(Point screen, bool held)
        {
            _ahead = true;
            _at = new Spot { X = (int)Math.Round(screen.X), Y = (int)Math.Round(screen.Y) };
            _pressed = held ? 1 : 0;
        }
        static bool _ahead;

        /// <summary>Only the keys of the messages sent here count: on the screen in use, Windows also tells of the Shift and Ctrl the person
        /// holds in another window.</summary>
        internal static void KeysOfMessages() => Instead("user32.dll", "GetKeyState", Sender);
        static readonly byte[] SentKeys = new byte[256];
        static readonly KeyDown Sender = key => (short)(SentKeys[key & 255] >= 0x80 ? -0x8000 : 0);

        /// <summary>A check or a picture, which nobody works: what the person at the PC does meanwhile with the mouse and the keys has no say in it,
        /// and nothing is dragged out of it.  (A button they held began a drag once: it hung from their pointer, and the check never ended.)</summary>
        internal static bool Alone { get; private set; }
        internal static void LeaveAlone()
        {
            Alone = true;
            OneWindowAfterNet();
            PointerOfMessages();
            Instead("user32.dll", "GetKeyState", Held);
            Instead("user32.dll", "GetKeyboardState", TellKeys);
            Instead("user32.dll", "SetKeyboardState", TakeKeys);
            if (!OnTheirDesktop()) return;
            Instead("user32.dll", "SetWindowPos", Put);
            _made = SetWindowsHookEx(5 /* WH_CBT */, Made, IntPtr.Zero, GetCurrentThreadId());
        }

        // Windows goes on after .NET has ended: COM, for one, may still take a window down. What it asks of the program then, .NET refuses, and a run
        // that passed ended with 0xC000041D, now and then. Here a window of Windows' own always goes at that moment, on this thread (as its value of
        // an FLS index), so that a run which leaves its hook (Made) behind always ends so.
        static void OneWindowAfterNet()
        {
            IntPtr window = CreateWindowEx(0, "Static", null, 0, 0, 0, 0, 0, new IntPtr(-3) /* HWND_MESSAGE */, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            uint index = FlsAlloc(GetProcAddress(LoadLibrary("user32.dll"), "DestroyWindow"));
            if (window == IntPtr.Zero || !FlsSetValue(index, window)) throw new InvalidOperationException("No window is left for the end");
        }
        [DllImport("kernel32.dll")] static extern uint FlsAlloc(IntPtr gone);
        [DllImport("kernel32.dll")] static extern bool FlsSetValue(uint index, IntPtr value);
        [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int exStyle, string type, string name, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        // Its keyboard is its own too: Windows takes over what is held on the real one when a window comes to the front, and never tells it of the
        // key let go in another program - a Ctrl the person held was down for the rest of the check.
        delegate int KeyBoard(IntPtr keys);
        static readonly byte[] Board = new byte[256];
        static readonly KeyBoard TellKeys = keys => { Marshal.Copy(Board, 0, keys, Board.Length); return 1; };
        static readonly KeyBoard TakeKeys = keys => { Marshal.Copy(keys, Board, 0, Board.Length); return 1; };

        // On a desktop of its own nobody sees the windows: they stand on its screen, where the menu check measures them.
        static bool OnTheirDesktop()
        {
            var name = new char[256];
            return !GetUserObjectInformation(GetThreadDesktop(GetCurrentThreadId()), 2 /* its name */, name, 2 * name.Length, out int bytes) || new string(name, 0, bytes / 2).TrimEnd('\0') == "Default";
        }
        [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint thread);
        [DllImport("user32.dll", EntryPoint = "GetUserObjectInformationW", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr of, int what, [Out] char[] value, int size, out int needed);

        // The windows of such a run stand far off the screen. WPF moves a menu that is on no screen to the nearest one, and there the person at the
        // PC saw it: it is put as far off as the window it belongs to.
        internal const int OffScreen = -32000;
        delegate int PutWindow(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("win32u.dll")] static extern int NtUserSetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        static readonly PutWindow Put = (window, after, x, y, width, height, flags) =>
            NtUserSetWindowPos(window, after, (flags & 2 /* stays where it is */) == 0 && x > OffScreen / 2 && (GetStyle(window, -16) & 0x40000000 /* inside another */) == 0 ? x + OffScreen : x,
                y, width, height, flags);

        // ... and so is one that Windows places itself, such as its window to choose a color: from the start, or it was seen for a moment.
        delegate IntPtr WindowMade(int code, IntPtr window, IntPtr made);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int kind, WindowMade told, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        const int DefaultPlace = unchecked((int)0x80000000);
        static readonly WindowMade Made = (code, window, made) =>
        {
            if (code == 3 /* HCBT_CREATEWND */)
            {
                IntPtr how = Marshal.ReadIntPtr(made);   // (CREATESTRUCT: y at 40, x at 44, the style at 48)
                int x = Marshal.ReadInt32(how, 44);
                if ((Marshal.ReadInt32(how, 48) & 0x40000000 /* inside another */) == 0 && (x == DefaultPlace || x > OffScreen / 2))
                {
                    Marshal.WriteInt32(how, 44, x == DefaultPlace ? OffScreen : x + OffScreen);
                    if (x == DefaultPlace) Marshal.WriteInt32(how, 40, 0);
                }
            }
            return CallNextHookEx(IntPtr.Zero, code, window, made);
        };
        // (the buttons of the mouse as its messages say)
        static readonly KeyDown Held = key => key > 0 && key < 7 && key != 3 ? Sender(key) : (short)(Board[key & 255] >= 0x80 ? -0x8000 : Board[key & 255] & 1);

        /// <summary>... and what is held down, for a film (Film).</summary>
        internal static void PointerOfMessages()
        {
            PointerAnswers();
            ComponentDispatcher.ThreadFilterMessage -= Read;
            ComponentDispatcher.ThreadFilterMessage += Read;
        }

        // Windows names no window in front on a desktop that is not on the screen: it is the one in use here, until "away.want" says that the
        // person went to another program ("front.want": they are back).
        delegate IntPtr FrontWindow();
        static bool _away;
        static readonly FrontWindow Front = () => _away ? IntPtr.Zero : GetActiveWindow();
        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        static void Leave(bool away)
        {
            _away = away;
            foreach (Window w in Application.Current.Windows.Cast<Window>().Where(w => w.IsVisible && (away ? w.IsActive : w == Application.Current.MainWindow)).ToList())
            {
                IntPtr handle = new WindowInteropHelper(w).Handle;
                SendMessage(handle, 0x001C, (IntPtr)(away ? 0 : 1), IntPtr.Zero);   // WM_ACTIVATEAPP, then WM_ACTIVATE
                SendMessage(handle, 0x0006, (IntPtr)(away ? 0 : 1), IntPtr.Zero);
            }
        }

        public static void Begin(string folder)
        {
            Instead("user32.dll", "GetForegroundWindow", Front);
            _held = Path.Combine(folder, "held.log");
            PointerAnswers();
            // Windows looks at the real pointer, which is on another desktop, and would say at once that it left: nothing was ever lit under it.
            Instead("user32.dll", "TrackMouseEvent", new byte[] { 0xB8, 1, 0, 0, 0, 0xC3 });
            Instead("shell32.dll", "ShellExecuteExW", Opened);
            // The person's clipboard and pointer are left alone: what would be put on the one, or hang from the other, is noted.
            void Held(string what) => File.AppendAllText(_held, "HELD BACK " + what + Environment.NewLine);
            (string[] Paths, bool Cut) taken = default;
            UI.FilesOut.Given = (paths, cut) =>
            {
                taken = (paths, cut);
                Held((cut ? "cut: " : "copy: ") + string.Join(" | ", paths));
            };
            UI.FileDrag.Dragged = (files, movable) => Held((movable ? "drag: " : "drag (to copy only): ") + string.Join(" | ", files.Paths));
            UI.PasteHere.Really = true;
            UI.PasteHere.Started = (order, folder) =>
            {
                Held((order ?? "paste") + " -> " + folder);
                if (order == null && taken.Paths != null && Application.Current.MainWindow is UI.MainWindow main) _ = UI.TransferHere.Run(main, main.CurrentPage, taken.Paths, folder, taken.Cut);
            };
            Core.ShellOps.Picked = paths => Held("File Explorer with these picked: " + string.Join(" | ", paths));
            Instead("kernel32.dll", "CreateProcessW", Started);
            // Windows' own error boxes come up on the screen in use whatever desktop the program is on: each counts as read (OK).
            // (in machine code: they also come while the program ends, when nothing of its own answers any more)
            Instead("ntdll.dll", "NtRaiseHardError", new byte[] { 0x48, 0x8B, 0x44, 0x24, 0x30, 0x48, 0x85, 0xC0, 0x74, 0x06, 0xC7, 0, 6, 0, 0, 0, 0x31, 0xC0, 0xC3 });
            ComponentDispatcher.ThreadFilterMessage += Read;
            _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Send, (s, e) => Pictures(folder), Dispatcher.CurrentDispatcher);
        }

        static void Read(ref MSG m, ref bool handled)
        {
            if (m.message >= 0x200 && m.message <= 0x209)   // the pointer and its buttons
            {
                int at = unchecked((int)m.lParam.ToInt64());
                var spot = new Spot { X = (short)at, Y = (short)(at >> 16) };
                ClientToScreen(m.hwnd, ref spot);
                _sent = spot;
                if (!_ahead) _at = spot;
                if (m.message == 0x201 || m.message == 0x203) Hold(1, true);
                else if (m.message == 0x202) Hold(1, false);
                else if (m.message == 0x204 || m.message == 0x206) Hold(2, true);
                else if (m.message == 0x205) Hold(2, false);
            }
            else if (m.message == 0x100 || m.message == 0x104) Hold((int)m.wParam, true);
            else if (m.message == 0x101 || m.message == 0x105) Hold((int)m.wParam, false);
        }

        static void Hold(int key, bool down)
        {
            var keys = new byte[256];
            GetKeyboardState(keys);
            keys[key & 255] = (byte)(down ? 0x80 : 0);
            int left = key == 0x10 ? 0xA0 : key == 0x11 ? 0xA2 : key == 0x12 ? 0xA4 : 0;   // (Shift, Ctrl, Alt: the left one)
            if (left != 0) keys[left] = keys[key];
            SentKeys[key & 255] = keys[key & 255];
            if (left != 0) SentKeys[left] = keys[left];
            SetKeyboardState(keys);
        }

        static void Pictures(string folder)
        {
            foreach (string want in Directory.GetFiles(folder, "*.want"))
            {
                try { File.Delete(want); }
                catch (IOException) { continue; }   // (still being written: at the next look)
                if (Path.GetFileName(want) == "end.want")
                {
                    Application.Current.Shutdown();
                    return;
                }
                string name = Path.GetFileNameWithoutExtension(want);
                if (name == "away" || name == "front")
                {
                    Leave(name == "away");
                    continue;
                }
                string file = Path.ChangeExtension(want, ".png");
                Save(file + ".part");
                File.Delete(file);
                File.Move(file + ".part", file);
            }
        }

        static void Save(string file)
        {
            var sources = PresentationSource.CurrentSources.OfType<HwndSource>().Where(s => s.RootVisual is UIElement { IsVisible: true }).ToDictionary(s => s.Handle);
            var windows = new List<(HwndSource Source, Rect Area)>();
            for (IntPtr h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2))   // from the front to the back
                if (sources.TryGetValue(h, out var source) && GetWindowRect(h, out var box))
                    windows.Add((source, new Rect(box.Left, box.Top, box.Right - box.Left, box.Bottom - box.Top)));
            if (windows.Count == 0) { File.WriteAllText(file, ""); return; }
            var all = windows.Select(w => w.Area).Aggregate(Rect.Union);
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                dc.DrawRectangle(Brushes.DimGray, null, new Rect(all.Size));
                foreach (var (source, area) in Enumerable.Reverse(windows))
                {
                    var dpi = source.CompositionTarget.TransformToDevice;
                    var picture = new RenderTargetBitmap((int)area.Width, (int)area.Height, 96 * dpi.M11, 96 * dpi.M22, PixelFormats.Pbgra32);
                    picture.Render(source.RootVisual);
                    dc.DrawImage(picture, new Rect(area.X - all.X, area.Y - all.Y, area.Width, area.Height));
                }
                dc.DrawEllipse(null, new Pen(Brushes.Magenta, 2), new Point(_at.X - all.X, _at.Y - all.Y), 5, 5);
            }
            var whole = new RenderTargetBitmap((int)all.Width, (int)all.Height, 96, 96, PixelFormats.Pbgra32);
            whole.Render(drawing);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(whole));
            using var to = File.Create(file);
            png.Save(to);
        }
    }
}
