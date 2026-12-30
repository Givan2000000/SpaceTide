using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using Spacetide.Core;
using Spacetide.Core.Copy;

namespace Spacetide.UI
{
    internal enum PasteMode { System, Ask, SpaceTide, Other, Unavailable }

    // The x64 shell extension receives all three Paste gestures. The standalone
    // desktop build falls back to a shortcut scoped to Explorer file views.
    [System.Security.SuppressUnmanagedCodeSecurity]
    internal sealed partial class ExplorerPaste : IDisposable
    {
        internal const string Switch = "--explorer-paste-keys", Direct = "--default";
        /// <summary>How File Explorer starts the listener for a paste that finds none (Launcher\Explorer.cpp, Wake).</summary>
        internal const string Wake = "--wake-explorer-paste";
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "SpaceTidePaste";
        internal const int Quit = 0x8009;
        internal const int StopForUpgrade = 0x8010;
        const int ShellRestored = 0x8011;
        const string Approval = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        internal const string ListenerClass = "SpaceTide.PasteListener";
        const int Hotkey = 1;
#if TESTS
        // --bench-listener starts a copy as the listener with this set to a folder of its own: the same start under a
        // name of its own, without the sign-in entry's say, Ctrl+V or a change to File Explorer's registration. Sent
        // ProbeAsk, it asks Ask each time's question about a file in that folder, notes when it was drawn, and closes it.
        // ProbeWarm starts the preparation and ProbeReady asks whether it has finished.
        internal const string ProbeVariable = "SPACETIDE_LISTENER_PROBE", ProbeFile = "probe.txt", ProbeReport = "asked.txt";
        internal const int ProbeAsk = 0x800B, ProbeWarm = 0x800C, ProbeReady = 0x800D;
        volatile int _prepared;
        static readonly string ProbeFolder = Environment.GetEnvironmentVariable(ProbeVariable);
        internal static readonly bool Probe = !string.IsNullOrEmpty(ProbeFolder);
        static readonly Stopwatch ProbeClock = new Stopwatch();
        static long _probeShown;
        internal static void ProbeShown() => _probeShown = ProbeClock.ElapsedMilliseconds;
#else
        internal static readonly bool Probe = false;
#endif
        static readonly string Command = ShellIntegration.QuoteArg(ShellIntegration.ExePath) + " " + Switch;
        internal static readonly string Title = WindowTitle(ShellIntegration.ExePath, Probe);
        internal static string WindowTitle(string exe, bool probe) =>
            Name + "." + Core.Copy.CopyHistory.PathHash(exe).ToString("x16") + (probe ? ".probe" : "");

        // The sign-in entry is the single source of truth. Removing our own
        // registration restores system paste, even if settings.ini is read-only.
        internal static PasteMode Inspect(RegistryKey key)
        {
            var value = key?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value == null) return PasteMode.System;
            if (string.Equals(value as string, Command, StringComparison.OrdinalIgnoreCase)) return PasteMode.Ask;
            return string.Equals(value as string, Command + " " + Direct, StringComparison.OrdinalIgnoreCase)
                ? PasteMode.SpaceTide : PasteMode.Other;
        }

        internal static PasteMode Status
        {
            get
            {
                try { using var key = Registry.CurrentUser.OpenSubKey(Run); return Inspect(key); }
                catch { return PasteMode.Unavailable; }
            }
        }

        internal static bool Enabled(PasteMode mode) => mode == PasteMode.Ask || mode == PasteMode.SpaceTide;

        // Respect Windows' Startup apps switch. A manual choice, or a paste, can run the listener now,
        // but it cannot change that independent Windows preference for future sign-ins.
        internal static bool StartupAllowed(RegistryKey user)
        {
            using var approval = user.OpenSubKey(Approval);
            var state = approval?.GetValue(Name);
            if (state == null) return true;
            if (!(state is byte[] bytes) || bytes.Length < 4) return false;
            uint value = BitConverter.ToUInt32(bytes, 0);
            return value == 2 || value == 6;
        }

        internal static bool StartupDisabled
        {
            get
            {
                try { return !StartupAllowed(Registry.CurrentUser); }
                catch { return false; }
            }
        }

        // A copy of SpaceTide that was moved or deleted leaves a sign-in command and a shell handler that hold
        // Ctrl+V for nobody. Settings may replace them. Only a fixed drive answers this at once and for good:
        // a copy on a removable or network drive may come back, and keeps its registration.
        static bool Missing(string path, params string[] names)
        {
            try
            {
                if (path == null || path.Length < 4 || path[1] != ':' || path[2] != '\\' || !char.IsLetter(path[0]) ||
                    Array.IndexOf(names, Path.GetFileName(path).ToLowerInvariant()) < 0 || Path.GetFullPath(path) != path ||
                    Native.GetDriveTypeW(path.Substring(0, 3)) != 3) return false;
                try { File.GetAttributes(path); }
                catch (FileNotFoundException) { return true; }
                catch (DirectoryNotFoundException) { return true; }
            }
            catch { } // Access denied, invalid paths and unavailable drives do not establish absence.
            return false;
        }

        internal static bool Stale(RegistryKey key)
        {
            if (!(key?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string command) ||
                !command.StartsWith("\"", StringComparison.Ordinal)) return false;
            int end = command.IndexOf('"', 2);
            if (end < 0) return false;
            string rest = command.Substring(end + 1);
            return (string.Equals(rest, " " + Switch, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(rest, " " + Switch + " " + Direct, StringComparison.OrdinalIgnoreCase)) &&
                Missing(command.Substring(1, end - 1), "spacetide.exe", "spacetidehelper.exe", "spacetide.paste.exe");
        }

        internal static bool StaleOther
        {
            get
            {
                try { using var key = Registry.CurrentUser.OpenSubKey(Run); return Inspect(key) == PasteMode.Other && Stale(key); }
                catch { return false; }
            }
        }

        internal static bool Write(RegistryKey key, PasteMode mode)
        {
            if (Inspect(key) == PasteMode.Other && !Stale(key)) return false;
            if (mode == PasteMode.System) key.DeleteValue(Name, false);
            else if (Enabled(mode)) key.SetValue(Name, mode == PasteMode.Ask ? Command : Command + " " + Direct);
            else return false;
            return true;
        }

        const string ClassId = "{9D87C608-50E3-49D8-B7DD-B34E9F7B56E1}";
        const string Server = @"CLSID\" + ClassId + @"\InprocServer32";
        // Beside the registration: the user chose this copy over a newer one on the PC, so a newer copy asks
        // before it takes Paste.
        const string Chosen = "Chosen";
        // Folder already covers drive roots. Registering the same handler on
        // Drive too can let a second copy tool take the paste before us.
        static readonly string[] DropTypes = { "Directory", "Folder", "*" };
        static string Hook(string type) => type + @"\shellex\DragDropHandlers\Zitah.SpaceTide";
        static bool Ours(RegistryKey server)
        {
            if (server == null) return true;
            string dll = server.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            if (string.Equals(dll, Library, StringComparison.OrdinalIgnoreCase)) return true;
            if (server.SubKeyCount != 0 || dll == null || !dll.EndsWith(@"\SpaceTide.Explorer.dll", StringComparison.OrdinalIgnoreCase)) return false;
            string exe = Path.Combine(Path.GetDirectoryName(dll), "SpaceTide.exe");
            if (!Missing(exe, "spacetide.exe")) return false;
            // Explorer can keep the old DLL on disk after the program was removed.
            // Claim that orphan only when both the path and the listener identify the same copy.
            var listener = server.GetValue("Listener");
            var model = server.GetValue("ThreadingModel");
            int values = server.ValueCount - (server.GetValue(Chosen) != null ? 1 : 0);
            return values == 3 && listener as string == WindowTitle(exe, false) && model as string == "Apartment" ||
                values == 1 && Missing(dll, "spacetide.explorer.dll");
        }

        internal static readonly string Library = Path.Combine(Path.GetDirectoryName(ShellIntegration.ExePath), "SpaceTide.Explorer.dll");
        internal static bool SupportsShell
        {
            get
            {
#if HOSTED_DESKTOP
                return File.Exists(Library) && !Arm64;
#else
                return false;
#endif
            }
        }

        // File Explorer on an ARM64 PC cannot load the x64 extension, so the listener watches the shortcut there.
        [DllImport("kernel32.dll")] static extern bool IsWow64Process2(IntPtr process, out ushort processMachine, out ushort nativeMachine);
        static readonly bool Arm64 = NativeArm64();
        static bool NativeArm64()
        {
            try { return IsWow64Process2(Native.GetCurrentProcess(), out _, out ushort native) && native == 0xAA64; }
            catch (EntryPointNotFoundException) { return false; } // (before Windows 10 1709, which no ARM64 PC runs)
        }

        static void RemoveHook(RegistryKey classes, string type, ShellIntegration.MenuRefresh refresh)
        {
            string key = Hook(type);
            using (var verb = classes.OpenSubKey(key))
                if (verb?.GetValue("") as string != ClassId || verb.ValueCount != 1 || verb.SubKeyCount != 0) return;
            classes.DeleteSubKey(key, false);
            refresh.Mark();
            ShellIntegration.Prune(classes, "", key);
        }

        internal static bool ShellInstalled(RegistryKey classes)
        {
            using var server = classes?.OpenSubKey(Server);
            if (server == null || !string.Equals(server.GetValue("") as string, Library, StringComparison.OrdinalIgnoreCase) ||
                server.GetValue("Listener") as string != Title || server.GetValue("ThreadingModel") as string != "Apartment") return false;
            foreach (string type in DropTypes)
            {
                using var hook = classes.OpenSubKey(Hook(type));
                if (hook?.GetValue("") as string != ClassId) return false;
            }
            return true;
        }

        // A preview upgraded in place has the same DLL path. Migrate its
        // old Drive registration even when the other hooks are up to date.
        internal static bool EnsureShell(RegistryKey classes, ShellIntegration.MenuRefresh refresh)
        {
            if (ShellInstalled(classes)) RemoveHook(classes, "Drive", refresh);
            else
            {
                using var server = classes.OpenSubKey(Server);
                if (!Ours(server)) return false;
                foreach (string type in DropTypes)
                {
                    using var hook = classes.OpenSubKey(Hook(type));
                    if (hook != null && hook.GetValue("") as string != ClassId) return false;
                }
                RegisterShell(classes, true, refresh);
            }
            return true;
        }

        // Only the per-user handler and CLSID belonging to this executable are
        // written. Other handlers keep their names, values and registration order.
        internal static void RegisterShell(RegistryKey classes, bool enable, ShellIntegration.MenuRefresh refresh)
        {
            using var existing = classes.OpenSubKey(Server);
            if (!Ours(existing))
            {
                if (!enable) return;
                throw new IOException(Words.Get("Another copy of SpaceTide controls Ctrl+V in File Explorer."));
            }
            if (enable)
            {
                foreach (string type in DropTypes)
                {
                    using var verb = classes.OpenSubKey(Hook(type));
                    if (verb != null && verb.GetValue("") as string != ClassId)
                        throw new IOException(Words.Get("Another program controls some File Explorer commands. No commands were changed."));
                }
                using var server = classes.CreateSubKey(Server);
                // (a registration taken from a copy that is gone does not keep that copy's mark)
                if (!string.Equals(server.GetValue("") as string, Library, StringComparison.OrdinalIgnoreCase)) server.DeleteValue(Chosen, false);
                server.SetValue("", Library);
                server.SetValue("ThreadingModel", "Apartment");
                server.SetValue("Listener", Title);
                refresh.Mark();
                foreach (string type in DropTypes)
                {
                    using var hook = classes.CreateSubKey(Hook(type));
                    hook.SetValue("", ClassId);
                }
                RemoveHook(classes, "Drive", refresh);
            }
            else if (existing != null)
            {
                refresh.Mark();
                foreach (string type in DropTypes) RemoveHook(classes, type, refresh);
                RemoveHook(classes, "Drive", refresh);
                classes.DeleteSubKey(Server, false);
                ShellIntegration.Prune(classes, "", Server);
            }
        }

        // A stale path still carries the user's exact choice. Restore it on failure
        // only if nobody else changed the entry while we were registering the handler.
        internal static bool ChangeMode(RegistryKey key, PasteMode mode, Action apply)
        {
            var previous = key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            var kind = previous == null ? RegistryValueKind.None : key.GetValueKind(Name);
            if (!Write(key, mode)) return false;
            try { apply(); }
            catch
            {
                if (Inspect(key) == mode)
                {
                    if (previous == null) key.DeleteValue(Name, false);
                    else key.SetValue(Name, previous, kind);
                }
                throw;
            }
            return true;
        }

        internal static string SetMode(PasteMode mode)
        {
            try
            {
                // A full administrator desktop cannot start the unelevated helper.
                if (Enabled(mode) && Elevation.IsAdministrator && !StandardDesktop())
                    return "File Explorer must be running without administrator rights.";
                using var key = Registry.CurrentUser.CreateSubKey(Run);
                using var refresh = new ShellIntegration.MenuRefresh();
                using var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
                string exe = ShellIntegration.ExePath;
                var window = ListenerWindow(exe, Title);
                bool changed = ChangeMode(key, mode, () =>
                {
                    if (!Enabled(mode))
                    {
                        RegisterShell(classes, false, refresh);
                        if (window != IntPtr.Zero) PostMessage(window, Quit, IntPtr.Zero, IntPtr.Zero);
                        return;
                    }
                    bool shell = SupportsShell;
                    using var prior = classes.OpenSubKey(Server);
                    if (shell) RegisterShell(classes, true, refresh);
                    if (window != IntPtr.Zero)
                    {
                        if (shell) PostMessage(window, ShellRestored, IntPtr.Zero, IntPtr.Zero);
                        return;
                    }
                    try
                    {
                        if (Elevation.IsAdministrator) ShellOps.StartFromDesktop(exe, Switch);
                        else Process.Start(new ProcessStartInfo(exe, Switch) { UseShellExecute = false })?.Dispose();
                    }
                    catch
                    {
                        if (shell && prior == null && Inspect(key) == mode) RegisterShell(classes, false, refresh);
                        throw;
                    }
                });
                return changed ? null : "Another copy of SpaceTide controls Ctrl+V in File Explorer.";
            }
            catch (Exception ex) { return ex.GetBaseException().Message; }
        }

        internal static void Check(uint sequence)
        {
            if (sequence == 0 || sequence != ShellIntegration.GetClipboardSequenceNumber())
                throw new IOException(Words.Get("The clipboard changed. Paste again."));
        }

        // Ask each time's two SpaceTide answers, and every paste with Always use SpaceTide: the paste helper does the rest.
        /// <param name="administrator">With administrator rights, which Windows asks for. Null if the user said no.</param>
        internal static Process Launch(ExplorerFolder folder, uint sequence, IntPtr owner, bool replace, bool? verify, bool administrator = false, string into = "") =>
            Begin((replace ? ShellIntegration.BatchPasteArg : ShellIntegration.PasteArg) + " " + ShellIntegration.QuoteArg(folder.Path),
                ShellIntegration.PasteNotes(sequence, owner, replace, verify, into), owner, administrator);

        /// <summary>The paste helper with items and a folder of its own (copy or move, NativePaste/Handed.cs), for this window.</summary>
        /// <param name="into">With administrator rights: which folder it was when the user was asked (CopyRun.FolderId).</param>
        internal static Process Hand(string order, IntPtr owner, bool? verify = null, bool administrator = false, string into = "") =>
            Begin(order, ShellIntegration.PasteNotes(1, owner, false, verify, into), owner, administrator);

        static Process Begin(string order, string[] notes, IntPtr owner, bool administrator)
        {
            string program = ShellIntegration.PasteProgram(ShellIntegration.ExePath);
            Process worker;
            if (administrator) worker = Elevation.Start(program, order + ShellIntegration.AsArguments(notes), owner);
            else
            {
                var start = new ProcessStartInfo(program, order) { UseShellExecute = false };
                ShellIntegration.Tell(notes, (name, value) =>
                {
                    if (value == null) start.EnvironmentVariables.Remove(name);
                    else start.EnvironmentVariables[name] = value;
                });
                worker = Process.Start(start);
            }
            if (worker != null && owner == Foreground) AllowSetForegroundWindow(worker.Id);
            return worker;
        }

        // The listener waits from sign-in on, most days for nothing. It runs on a message loop of its own and loads WPF
        // for Ask each time's question only (Prepare): a WPF window, even an unseen one, starts WPF's renderer, which
        // loaded the graphics driver into a process that never drew. Nothing on the way to the loop may name a WPF type,
        // or compiling it loads WPF: what does is kept in methods of its own (NoInlining).
        internal static bool Listens(string[] args, int first = 0)
        {
            int count = args.Length - first;
            return count == 1 && args[first] == Wake ||
                count > 0 && args[first] == Switch && (count == 1 || count == 2 && args[first + 1] == Direct);
        }

        const int Pending = 0x800A, Finished = 0x800E, Ended = 0x800F;
        static UnhandledExceptionEventHandler _crash;
        readonly MessageWindow _window;
        readonly WinEvent _changed;
        IntPtr _foreground, _focus;
        bool _registered, _disposed, _choosing, _interface, _clipboard, _warming, _stopping;
        uint _watching;

        // A paste may revive a stopped listener. Recheck the opt-in after launch,
        // without repairing or changing the user's shell registration. Windows' Startup apps
        // switch has no say here: it is about starting at sign-in, and this is the user's paste.
        internal static bool CanWake(RegistryKey user)
        {
            using var run = user.OpenSubKey(Run);
            using var classes = user.OpenSubKey(@"Software\Classes");
            return Enabled(Inspect(run)) && ShellInstalled(classes);
        }

        internal static int Listen(bool fromShell = false)
        {
            // As the app starts: no Windows dialog about a drive without media, and a log of a crash.
            Native.SetErrorMode(Native.GetErrorMode() | Native.SEM_FAILCRITICALERRORS);
            _crash = (s, e) => App.WriteCrash("background thread", e.ExceptionObject as Exception);
            AppDomain.CurrentDomain.UnhandledException += _crash;
            try
            {
                if (!Probe && (Elevation.IsAdministrator ||
                    (fromShell ? !SupportsShell || !CanWake(Registry.CurrentUser) : !Enabled(Status)))) return 1;
                using var owner = SingleInstance.TryClaim(@"Local\" + Title);
                if (owner == null) return 0;
                using var listener = new ExplorerPaste(fromShell);
                return Loop();
            }
            catch (Exception ex)
            {
                Failed(ex);
                return 2;
            }
        }

        static int Loop()
        {
            while (true)
            {
                int got = GetMessage(out var message, IntPtr.Zero, 0, 0);
                if (got == 0) return (int)message.W; // WM_QUIT
                if (got < 0) throw new System.ComponentModel.Win32Exception();
                TranslateMessage(ref message);
                DispatchMessage(ref message);
            }
        }

        ExplorerPaste(bool fromShell)
        {
            _window = new MessageWindow(ListenerClass, Title, Message, Fail);
            if (Probe) return; // Probe runs never open the live shell registration.
            bool shell = fromShell;
            if (!shell && SupportsShell)
            {
                // An earlier portable preview may already have enabled the shortcut.
                // Only upgrade the registration for this exact opted-in executable.
                using var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
                using var refresh = new ShellIntegration.MenuRefresh();
                shell = Enabled(Status) && EnsureShell(classes, refresh);
            }
            // Copied files come before their paste, and prepare Ask each time's question (Copied). Files copied before
            // the listener started count as copied now.
            _clipboard = AddClipboardFormatListener(_window.Handle);
            if (_clipboard) PostMessage(_window.Handle, 0x031d, IntPtr.Zero, IntPtr.Zero); // WM_CLIPBOARDUPDATE
            if (shell) return; // the drop handler brings File Explorer's pastes
            _changed = (hook, kind, hwnd, obj, child, thread, time) =>
            {
                try { Refresh(); }
                catch (Exception ex) { Fail(ex); }
            };
            _foreground = Watch(3, 0); // EVENT_SYSTEM_FOREGROUND
            if (_foreground == IntPtr.Zero || !_clipboard)
                throw new System.ComponentModel.Win32Exception();
            Refresh();
        }

        IntPtr Watch(uint kind, uint process) => SetWinEventHook(kind, kind, IntPtr.Zero, _changed, process, 0, 0);

        internal static string Class(IntPtr window)
        {
            var name = new StringBuilder(64);
            return GetClassName(window, name, name.Capacity) == 0 ? "" : name.ToString();
        }

        static bool ExplorerFrame(string frame) =>
            frame == "CabinetWClass" || frame == "ExploreWClass" || frame == "Progman" || frame == "WorkerW";

        internal static bool FileView(string frame, string focus) => ExplorerFrame(frame) &&
            (focus == "DirectUIHWND" || focus == "SysListView32" || focus == "SHELLDLL_DefView");

        // Address/search boxes, inline rename, the navigation tree and previews
        // must keep their own paste behavior. A tab's DefView identifies its folder.
        internal static IntPtr Foreground => ShellIntegration.GetForegroundWindow();

        static IntPtr FocusedView(out uint process)
        {
            process = 0;
            if (!IsClipboardFormatAvailable(15)) return IntPtr.Zero; // CF_HDROP
            var root = Foreground;
            string frame = Class(root);
            if (!ExplorerFrame(frame)) return IntPtr.Zero;
            uint thread = GetWindowThreadProcessId(root, out process);
            var info = new GuiThread { Size = Marshal.SizeOf<GuiThread>() };
            if (thread == 0 || !GetGUIThreadInfo(thread, ref info) || !FileView(frame, Class(info.Focus))) return IntPtr.Zero;
            for (IntPtr at = info.Focus; at != IntPtr.Zero && at != root; at = GetParent(at))
                if (Class(at) == "SHELLDLL_DefView" && IsChild(root, at)) return at;
            return IntPtr.Zero;
        }

        void Refresh()
        {
            if (_disposed || _stopping || _choosing || _foreground == IntPtr.Zero) return;
            IntPtr view = FocusedView(out uint process);
            if (_watching != process)
            {
                if (_focus != IntPtr.Zero) UnhookWinEvent(_focus);
                _focus = process == 0 ? IntPtr.Zero : Watch(0x8005, process); // EVENT_OBJECT_FOCUS
                _watching = process;
            }
            bool want = view != IntPtr.Zero && _focus != IntPtr.Zero;
            if (want == _registered) return;
            if (want && !Enabled(Status)) { Stop(); return; }
            if (want) _registered = RegisterHotKey(_window.Handle, Hotkey, 0x4002, 0x56); // MOD_NOREPEAT | MOD_CONTROL, V
            else ReleaseKey();
        }

        void ReleaseKey()
        {
            if (_registered) UnregisterHotKey(_window.Handle, Hotkey);
            _registered = false;
        }

        IntPtr Message(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x004a) // WM_COPYDATA from the filesystem drop handler
            {
                handled = true;
                if (Probe || _disposed || _stopping || _choosing || _foreground != IntPtr.Zero || l == IntPtr.Zero || w != Foreground || !ExplorerFrame(Class(w))) return IntPtr.Zero;
                var packet = Marshal.PtrToStructure<PasteData>(l);
                if ((packet.Tag.ToInt64() >> 32) != 0x53545053 || packet.Path == IntPtr.Zero ||
                    packet.Bytes <= 0 || packet.Bytes > 65534 || (packet.Bytes & 1) != 0) return IntPtr.Zero;
                uint sequence = unchecked((uint)packet.Tag.ToInt64());
                if (sequence == 0 || sequence != ShellIntegration.GetClipboardSequenceNumber()) return IntPtr.Zero;
                string target = ShellIntegration.TransferPath(Marshal.PtrToStringUni(packet.Path, packet.Bytes / 2), destination: true);
                var mode = Status;
                if (target == null) return IntPtr.Zero;
                if (!Enabled(mode))
                {
                    // The sign-in command has gone, by a cleaner or by hand. Leave, so that File Explorer
                    // finds no listener and pastes by itself from now on.
                    Stop();
                    return IntPtr.Zero;
                }
                _choosing = true;
                ReleaseKey();
                Later(() => Choose(IntPtr.Zero, sequence, mode, target, w));
                return new IntPtr(1);
            }
            if (msg == ShellRestored)
            {
                handled = true;
                // Only stop watching the shortcut after independently confirming the repaired
                // registration. Keep the listener and any question it already accepted alive.
                if (_foreground != IntPtr.Zero && !_disposed && !_stopping)
                {
                    try
                    {
                        using var classes = Registry.CurrentUser.OpenSubKey(@"Software\Classes");
                        if (Enabled(Status) && SupportsShell && ShellInstalled(classes)) ReleaseShortcut();
                    }
                    catch { } // An unavailable registration leaves the shortcut in place.
                }
            }
            else if (msg == Finished)
            {
                handled = true;
                _choosing = false;
                Refresh();
            }
            else if (msg == Ended)
            {
                handled = true;
                PostQuitMessage(w.ToInt32());
            }
            else if (msg == StopForUpgrade)
            {
                handled = true;
                // Never close a question, or lose a paste already accepted. SpaceTide's transfers
                // are separate processes and stay untouched. A system paste chosen in the question
                // copies in this process, with Windows' own progress window: wait for it.
                if (_choosing || !Idle(_window.Handle)) return IntPtr.Zero;
                Stop();
                return new IntPtr(1);
            }
#if TESTS
            else if (msg == ProbeAsk && Probe && !_choosing)
            {
                handled = true;
                _choosing = true;
                ProbeClock.Restart();
                Later(ProbeQuestion);
            }
            else if (msg == ProbeWarm && Probe)
            {
                handled = true;
                var warm = Stopwatch.StartNew();
                Later(() => { Prepare(true); _prepared = 1 + (int)warm.ElapsedMilliseconds; });
                return new IntPtr(1);
            }
            else if (msg == ProbeReady && Probe)
            {
                handled = true;
                return new IntPtr(_prepared);
            }
#endif
            else if (msg == Quit && (Probe || !Enabled(Status)))
            {
                // (a system paste still copying in this process ends first: ask again in a moment)
                if (Probe || Idle(_window.Handle)) Stop();
                else SetTimer(_window.Handle, new IntPtr(Quit), 2000, IntPtr.Zero);
            }
            else if (msg == 0x0113 && w.ToInt64() == Quit) // WM_TIMER
            {
                handled = true;
                KillTimer(_window.Handle, w);
                PostMessage(_window.Handle, Quit, IntPtr.Zero, IntPtr.Zero);
            }
            else if (msg == 0x031d) // WM_CLIPBOARDUPDATE
            {
                Refresh();
                Copied();
            }
            else if (msg == 0x0312 && w.ToInt32() == Hotkey && _registered)
            {
                handled = true;
                var view = FocusedView(out _);
                ReleaseKey();
                var mode = Status;
                if (!Enabled(mode)) Stop();
                else
                {
                    _choosing = true;
                    uint sequence = ShellIntegration.GetClipboardSequenceNumber();
                    Later(() => Choose(view, sequence, mode));
                }
            }
            return IntPtr.Zero;
        }

        // Once WPF is up, let it close any question on the thread that owns it.
        void Stop(int code = 0)
        {
            if (_stopping) return;
            _stopping = true;
            ReleaseKey();
            if (!_workerStarted) End(code);
            else Later(() =>
            {
                if (_interface) Shutdown(code);
                else End(code);
            });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Shutdown(int code) => Application.Current?.Shutdown(code);

        void End(int code)
        {
            PostMessage(_window.Handle, Ended, new IntPtr(code), IntPtr.Zero);
            if (_workerStarted) PostQuitMessage(code);
        }

        // An error ends the listener and says why, as an error before the app's window is up ends its start.
        void Fail(Exception ex)
        {
            Failed(ex);
            Stop(2);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Failed(Exception ex)
        {
            App.WriteCrash("UI thread", ex);
            App.StartFailed(ex);
        }

        void Choose(IntPtr view, uint sequence, PasteMode mode, string target = null, IntPtr owner = default)
        {
            try
            {
                Check(sequence);
                if (target == null)
                {
                    if (view == IntPtr.Zero || view != FocusedView(out _)) throw new IOException(Words.Get("Paste did not start. Try again."));
                    owner = Foreground;
                }
                var folder = target == null ? ExplorerFolder.Resolve(view) : new ExplorerFolder(target);
                if (folder == null) throw new InvalidOperationException(Words.Get("Use Paste in File Explorer for this location."));
                if ((target == null && view != FocusedView(out _)) || Status != mode || Foreground != owner)
                    throw new IOException(Words.Get("Paste did not start. Try again."));
                sequence = FileDrop.Capture(sequence, mode == PasteMode.Ask, out var selection, out bool move, out int folders);
                if (mode == PasteMode.SpaceTide)
                {
                    if (!Permitted(folder, ref sequence, owner, selection, move, out bool administrator, out string into)) return;
                    Check(sequence);
                    if (Status != mode) throw new IOException(Words.Get("Paste did not start. Try again."));
                    Launch(folder, sequence, owner, false, null, administrator, into)?.Dispose();
                }
                else Ask(folder, sequence, owner, selection, folders, move);
            }
            catch (Exception ex)
            {
                // Windows' own box, the one WPF's MessageBox shows, without loading WPF for it.
                ErrorLanguage();
                MessageBoxW(owner == Foreground ? owner : IntPtr.Zero, TextRuns.Boxed(CopyStatus.Sentence(ex.GetBaseException().Message)),
                    "SpaceTide", 0x10030); // MB_OK | MB_ICONWARNING | MB_SETFOREGROUND
            }
            finally { PostMessage(_window.Handle, Finished, IntPtr.Zero, IntPtr.Zero); }
        }

        /// <summary>Asks before a paste that only an administrator may do, whatever Paste is set to ask. SpaceTide does it, with the
        /// rights Windows gives for this one paste; File Explorer, where a program with those rights does not find the items.</summary>
        /// <returns>Whether SpaceTide is to paste. If not, the user said no, or File Explorer pastes.</returns>
        internal static bool Permitted(ExplorerFolder folder, ref uint sequence, IntPtr owner, string[] items, bool move, out bool administrator, out string into)
        {
            administrator = false;
            into = "";
            uint clipboard = sequence;
            string[] Read()
            {
                if (items == null) clipboard = FileDrop.Capture(clipboard, preview: true, out items, out _);
                return items;
            }
            var mode = Status;
            string locked = folder.NeedsAdministrator(Read, move);
            if (locked != null) administrator = Elevation.Sees(Read().Append(folder.Path));
            sequence = clipboard;
            if (locked == null) return true;
            if (administrator) into = CopyRun.FolderId(folder.Path);
            ErrorLanguage();
            string asks = !administrator ? "Let File Explorer, or the copy program you use with it, paste here?"
                : Elevation.WindowsAsks ? "Windows will ask for your permission." : null;
            if (!AskInOwnLook(owner, locked, asks == null ? null : Words.Get(asks), Words.Get(administrator ? "Paste with SpaceTide" : "Paste with File Explorer"), no: !administrator)) return false;
            if (Status != mode) throw new IOException(Words.Get("Paste did not start. Try again."));
            if (!administrator) folder.Paste(sequence);
            return administrator;
        }

        // (It reads the settings, and loads what works the colors out of them. No other paste comes here.)
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool AskInOwnLook(IntPtr owner, string place, string text, string yes, bool no)
        {
            try { Settings.LoadForTransfer(); }
            catch (Exception) { }    // (in the colors it has without them)
            return PasteConflict.Ask(owner, Words.Get("Needs administrator rights."), place, text, yes, no);
        }

        // A successful direct paste never needs settings or translations in this process.
        static void ErrorLanguage()
        {
            try
            {
                Words.Initialize(SetupLanguage.Saved());
            }
            catch (Exception) { } // still show the original problem
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void Ask(ExplorerFolder folder, uint sequence, IntPtr owner, string[] selection, int folders, bool move)
        {
            Prepare(false); // the question takes its look itself
            PasteChoice.ShowFor(folder, sequence, owner, selection, folders, move);
        }

        // With Ask each time, files copied prepare the question their paste asks, so that it shows at once. Always use
        // SpaceTide asks about administrator rights alone, without a WPF window (AskInOwnLook).
        void Copied()
        {
            if (_warming || _stopping || _disposed || !_clipboard || !IsClipboardFormatAvailable(15) || Status != PasteMode.Ask) return; // CF_HDROP
            _warming = true;
            Later(() =>
            {
                try { Prepare(true); }
                catch (Exception) { } // the question tries again, and says what went wrong
            });
        }

        // WPF, the app, WPF's renderer and, ahead of the question, its look: on the first question, the most of the time
        // it took. They stay for the next.
        [MethodImpl(MethodImplOptions.NoInlining)]
        void Prepare(bool look)
        {
            if (!_interface)
            {
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly; // as the paste windows
                var app = App.Create();
                _interface = true;
                AppDomain.CurrentDomain.UnhandledException -= _crash; // the app's own handlers log from here on
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.Exit += (s, e) => End(e.ApplicationExitCode);
                // The renderer starts with WPF's first window: one that is never shown, under another name than the listener's.
                new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters(Name) { ParentWindow = new IntPtr(-3), WindowStyle = 0 }).Dispose();
            }
            if (look) PasteChoice.PrepareLook();
        }

        [DllImport("user32.dll")]
        static extern IntPtr SendMessageTimeoutW(IntPtr hwnd, int message, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr answer);

#if TESTS
        // The question a paste of the probe folder's file into that folder asks, without the clipboard or File
        // Explorer: from the request to the question drawn, and to it closed.
        void ProbeQuestion()
        {
            string line;
            try
            {
                if (SendMessageTimeoutW(_window.Handle, StopForUpgrade, IntPtr.Zero, IntPtr.Zero, 2, 1500, out var idle) == IntPtr.Zero ||
                    idle != IntPtr.Zero) throw new InvalidOperationException("The listener must refuse to quit during a paste.");
                _probeShown = -1;
                Ask(new ExplorerFolder(ProbeFolder), ShellIntegration.GetClipboardSequenceNumber(), IntPtr.Zero,
                    new[] { Path.Combine(ProbeFolder, ProbeFile) }, 0, false);
                line = _probeShown + " " + ProbeClock.ElapsedMilliseconds;
            }
            catch (Exception ex) { line = "failed: " + ex.GetBaseException().Message; }
            finally { PostMessage(_window.Handle, Finished, IntPtr.Zero, IntPtr.Zero); }
            File.AppendAllText(Path.Combine(ProbeFolder, ProbeReport), line + Environment.NewLine);
        }
#endif

        void ReleaseShortcut()
        {
            ReleaseKey();
            if (_focus != IntPtr.Zero) UnhookWinEvent(_focus);
            if (_foreground != IntPtr.Zero) UnhookWinEvent(_foreground);
            _focus = _foreground = IntPtr.Zero;
        }

        public void Dispose()
        {
            _disposed = true;
            ReleaseShortcut();
            if (_clipboard) RemoveClipboardFormatListener(_window.Handle);
            _window.Dispose();
        }

        // A window of Windows' own, not WPF's: an HwndSource starts WPF's renderer, which loads the graphics driver
        // into a process that never draws.
        sealed class MessageWindow : IDisposable
        {
            delegate IntPtr Procedure(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
            internal delegate IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled);
            readonly Procedure _procedure;
            readonly Hook _hook;
            readonly Action<Exception> _failed;
            internal IntPtr Handle { get; }

            internal MessageWindow(string className, string title, Hook hook, Action<Exception> failed)
            {
                _hook = hook;
                _failed = failed;
                _procedure = Receive;
                var module = GetModuleHandle(null);
                var type = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Procedure = Marshal.GetFunctionPointerForDelegate(_procedure),
                    Instance = module, Name = className };
                if (RegisterClassEx(ref type) == 0 && Marshal.GetLastWin32Error() != 1410) throw new System.ComponentModel.Win32Exception(); // ERROR_CLASS_ALREADY_EXISTS
                Handle = CreateWindowEx(0, type.Name, title, 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, module, IntPtr.Zero);
                if (Handle == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            }

            // No exception may unwind through the Windows code that called the window: the listener's own handler
            // takes it, as WPF's took one from the HwndSource.
            IntPtr Receive(IntPtr hwnd, int msg, IntPtr w, IntPtr l)
            {
                bool handled = false;
                try
                {
                    IntPtr result = _hook(hwnd, msg, w, l, ref handled);
                    if (handled) return result;
                }
                catch (Exception ex)
                {
                    _failed(ex);
                    return IntPtr.Zero;
                }
                return DefWindowProc(hwnd, msg, w, l);
            }

            public void Dispose() => DestroyWindow(Handle);

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            struct WindowClass
            {
                internal int Size, Style;
                internal IntPtr Procedure;
                internal int ClassExtra, WindowExtra;
                internal IntPtr Instance, Icon, Cursor, Background;
                internal string Menu, Name;
                internal IntPtr SmallIcon;
            }
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
            [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassEx(ref WindowClass type);
            [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(int exStyle, string type, string name, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
            [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PasteData { public IntPtr Tag; public int Bytes; public IntPtr Path; }

        [StructLayout(LayoutKind.Sequential)]
        struct Msg { internal IntPtr Window; internal int Message; internal IntPtr W, L; internal int Time, X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        struct GuiThread
        {
            internal int Size, Flags;
            internal IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            internal int Left, Top, Right, Bottom;
        }

        delegate void WinEvent(IntPtr hook, uint kind, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr dll, WinEvent callback, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint id, ref GuiThread info);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string type, string name);
        [DllImport("user32.dll", SetLastError = true)] static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr window, IntPtr id, uint ms, IntPtr callback);
        [DllImport("user32.dll")] static extern bool KillTimer(IntPtr window, IntPtr id);

        delegate bool VisitWindow(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(VisitWindow visit, IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);

        // Whether the listener's process shows no window: no question, and no system paste still copying.
        static bool Idle(IntPtr listener)
        {
            // An Explorer-owned modal dialog isn't necessarily the process's MainWindow.
            if (GetWindowThreadProcessId(listener, out uint owner) == 0) return false;
            return EnumWindows((window, _) => GetWindowThreadProcessId(window, out uint pid) == 0 ||
                pid != owner || !IsWindowVisible(window), IntPtr.Zero);
        }
        [DllImport("user32.dll")] static extern void PostQuitMessage(int code);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, int modifiers, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMessage(out Msg message, IntPtr hwnd, int min, int max);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref Msg message);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DispatchMessage(ref Msg message);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
    }
}
