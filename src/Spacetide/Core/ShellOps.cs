using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    /// <summary>Explorer integration and safe deletion helpers.</summary>
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    public static partial class ShellOps
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHELLEXECUTEINFO
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            public string lpVerb;
            public string lpFile;
            public string lpParameters;
            public string lpDirectory;
            public int nShow;
            public IntPtr hInstApp;
            public IntPtr lpIDList;
            public string lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIcon;
            public IntPtr hProcess;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO lpExecInfo);

        [StructLayout(LayoutKind.Sequential)]
        struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct SHQUERYRBINFO_X86
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
        static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
        static extern int SHQueryRecycleBinX86(string pszRootPath, ref SHQUERYRBINFO_X86 pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        const uint SHERB_NOCONFIRMATION = 1, SHERB_NOPROGRESSUI = 2, SHERB_NOSOUND = 4;

        /// <summary>
        /// The full path of one of Windows' own programs.  A bare name is looked for in the working folder first, and this
        /// app runs as administrator: a "powershell.exe" lying in a folder someone looks at must never be the one started.
        /// </summary>
        internal static string SystemProgram(string name) => Path.Combine(Environment.SystemDirectory, name);

        /// <summary>A bare name of one of Windows' own programs ("cmd.exe", "devmgmt.msc") as its full path; anything else as it is.</summary>
        internal static string OwnProgram(string target)
        {
            if (target.Length == 0 || target.IndexOfAny(NotInNames) >= 0) return target;
            string full = SystemProgram(target);
            return File.Exists(full) ? full : target;
        }

        static readonly char[] NotInNames = Path.GetInvalidFileNameChars();
        static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

        static bool Start(string args)
        {
            try { Process.Start(Explorer, args); return true; }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException || ex is IOException) { return false; }
        }

        internal static bool There(string path) => File.Exists(path) || Directory.Exists(path);

        // Each asks the disk first: a drive that sleeps, or a share that is off, takes its time to answer.  From the window they
        // are called through Actions, which waits elsewhere and says what could not be opened.

        /// <summary>Opens Explorer with the item selected (or the folder it was in, when it is gone).  False when neither is there.</summary>
        public static bool ShowInExplorer(string path)
        {
            if (There(path)) return Start("/select,\"" + Reachable(NearestShown(path)) + "\"");
            string parent = FileTree.Above(path);
            return Directory.Exists(parent) && OpenFolder(parent);
        }

        /// <summary>
        /// Opens a file with the program Windows has for it.  Explorer does the opening, so the program runs with
        /// the user's normal rights even when this app runs as administrator.
        /// </summary>
        public static bool Open(string path) => There(path) && Reachable(path) is string near && Start("\"" + near + "\"");

        internal enum Prompt { PowerShell, Administrator, Command, Terminal }

        /// <summary>Windows Terminal, where it is installed: Windows lists it there for each person.</summary>
        internal static readonly string Terminal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");

        /// <summary>A window for typing commands, in the folder.  It has the person's own rights even when this app runs as administrator,
        /// unless the administrator's are asked for.</summary>
        internal static void OpenPrompt(Prompt prompt, string folder)
        {
            if (!Directory.Exists(folder)) folder = Path.GetDirectoryName(folder);
            if (folder == null || !Directory.Exists(folder)) throw new DirectoryNotFoundException();
            string powerShell = SystemProgram(@"WindowsPowerShell\v1.0\powershell.exe");
            if (prompt == Prompt.Administrator)
                // (started with more rights than this app has, it would open in Windows' own folder: it is told where to go)
                Process.Start(new ProcessStartInfo(powerShell, "-NoExit -NoLogo -Command \"Set-Location -LiteralPath '" + Programs.InstalledApps.InQuotes(folder) + "'\"")
                    { UseShellExecute = true, Verb = "runas" });
            else if (prompt == Prompt.PowerShell) StartAsPerson(powerShell, "-NoExit -NoLogo", folder);
            else if (prompt == Prompt.Command) StartAsPerson(SystemProgram("cmd.exe"), "", folder);
            else StartAsPerson(Terminal, "-d .", folder);
        }

        /// <summary>Starts what is typed as a command ("cmd", "code .") in the folder, as the path field of File Explorer does.  False where no
        /// installed program has that name; one of that name in the folder itself is never started.</summary>
        internal static bool Run(string line, string folder)
        {
            int end = line.IndexOf(' ');
            string name = end < 0 ? line : line.Substring(0, end), program = Installed(name);
            if (program == null) return false;
            Starting(program, end < 0 ? "" : line.Substring(end + 1), folder);
            return true;
        }

        internal static Action<string, string, string> Starting = StartAsPerson;     // (checks start nothing)

        static string Installed(string name)
        {
            if (name.Length == 0 || name.IndexOfAny(NotInNames) >= 0) return null;
            var ends = Path.HasExtension(name) ? new[] { "" } : (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.BAT;.CMD").Split(';');
            foreach (string part in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                string at = part.Trim().Trim('"');
                if (at.Length < 3 || at.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathRooted(at)) continue;
                foreach (string ending in ends)
                    if (File.Exists(Path.Combine(at, name + ending))) return Path.Combine(at, name + ending);
            }
            foreach (var hive in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
                using (var key = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + (Path.HasExtension(name) ? name : name + ".exe")))
                    if ((key?.GetValue(null) as string)?.Trim('"') is { Length: > 0 } listed && File.Exists(listed)) return listed;
            return null;
        }

        /// <summary>Windows' question which program to open the file with.  What is chosen runs with the person's own rights.</summary>
        internal static void OpenWith(string path) => StartAsPerson(SystemProgram("rundll32.exe"), "shell32.dll,OpenAs_RunDLL " + path, "");

        /// <summary>Starts a program with the rights the person has in File Explorer, also from this app as administrator.</summary>
        static void StartAsPerson(string exe, string args, string folder)
        {
            if (!Elevation.IsAdministrator) Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = folder });
            else StartFromDesktop(exe, args, folder);
        }

        /// <summary>Starts a program from this app as administrator with the rights of the signed-in person's desktop.
        /// Throws a Win32Exception when Windows does not let it.</summary>
        internal static void StartFromDesktop(string exe, string args, string folder = "")
        {
            try { if (AskDesktop(exe, args, folder)) return; }
            catch (Exception ex) when (ex is COMException || ex is TargetInvocationException || ex is MissingMethodException || ex is InvalidCastException) { }
            StartWithDesktopRights(exe, args, folder);
        }

        // The desktop's automation object runs as the signed-in Explorer user. False when a part of it is not there: File
        // Explorer is just starting, or another program stands in for its desktop.
        static bool AskDesktop(string exe, string args, string folder)
        {
            object Get(object o, string name) => o?.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null);
            var shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true));
            var windows = shell.GetType().InvokeMember("Windows", BindingFlags.InvokeMethod, null, shell, null);
            if (windows == null) return false;
            var refs = new ParameterModifier(5);
            refs[0] = refs[1] = refs[3] = true;
            var desktop = windows.GetType().InvokeMember("FindWindowSW", BindingFlags.InvokeMethod, null, windows,
                new object[] { 0, 0, 8, 0, 1 }, new[] { refs }, null, null);
            var app = Get(Get(desktop, "Document"), "Application");
            if (app == null) return false;
            app.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, app, new object[] { exe, args, folder, "open", 1 });
            return true;
        }

        // The rights are the desktop's own, copied from the program that shows it.
        static void StartWithDesktopRights(string exe, string args, string folder)
        {
            const uint query = 0x1000, duplicate = 0x2, all = 0x18B;   // (assign, duplicate, query, change the default and the session)
            IntPtr process = IntPtr.Zero, token = IntPtr.Zero, copy = IntPtr.Zero;
            try
            {
                var start = new STARTUPINFO { Size = Marshal.SizeOf<STARTUPINFO>() };
                if (GetWindowThreadProcessId(GetShellWindow(), out uint desktop) == 0 ||
                    (process = OpenProcess(query, false, desktop)) == IntPtr.Zero ||
                    !Native.OpenProcessToken(process, duplicate, out token) ||
                    !DuplicateTokenEx(token, all, IntPtr.Zero, 2, 1, out copy) ||
                    !CreateProcessWithTokenW(copy, 0, exe, new System.Text.StringBuilder("\"" + exe + "\" " + args), 0, IntPtr.Zero,
                        folder.Length == 0 ? null : folder, ref start, out var started))
                    throw new System.ComponentModel.Win32Exception();
                Native.CloseHandle(started.Thread);
                Native.CloseHandle(started.Process);
            }
            finally
            {
                foreach (var handle in new[] { copy, token, process })
                    if (handle != IntPtr.Zero) Native.CloseHandle(handle);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct STARTUPINFO
        {
            public int Size;
            IntPtr reserved, desktop, title;
            int x, y, width, height, columns, rows, fill, flags;
            short show, more;
            IntPtr data, input, output, error;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PROCESS_INFORMATION { public IntPtr Process, Thread; int process, thread; }

        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint rights, bool inherit, uint process);
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool DuplicateTokenEx(IntPtr token, uint rights, IntPtr attributes, int level, int kind, out IntPtr copy);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool CreateProcessWithTokenW(IntPtr token, int logon, string program, System.Text.StringBuilder command, int flags,
            IntPtr environment, string folder, ref STARTUPINFO start, out PROCESS_INFORMATION started);

        /// <summary>(asked first: Explorer opens Documents for a folder that is not there)</summary>
        public static bool OpenFolder(string path) => Directory.Exists(path) && Start("\"" + Reachable(NearestShown(path)) + "\"");

        public static void OpenWithShell(string target, string args = null)
        {
            try { Process.Start(new ProcessStartInfo(OwnProgram(target), args ?? "") { UseShellExecute = true }); } catch { }
        }

        public static bool ShowProperties(string path)
        {
            var info = new SHELLEXECUTEINFO
            {
                cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFO)),
                lpVerb = "properties",
                lpFile = path,
                nShow = 1,
                fMask = 0x0000040C, // SEE_MASK_INVOKEIDLIST | SEE_MASK_FLAG_NO_UI (said here)
            };
            return ShellExecuteEx(ref info);
        }

        // A built-in reader ejects its media through Explorer. Windows reports when it can be removed.
        internal static string RequestMediaEject(VolumeInfo drive, IntPtr owner)
        {
            if (drive.Kind != DriveKind.Removable || drive.Eject?.VolumeName == null ||
                VolumeInfo.VolumeName(drive.Letter) != drive.Eject.VolumeName) return "The drive has changed.";
            var info = new SHELLEXECUTEINFO
            {
                cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFO)), hwnd = owner, lpVerb = "eject",
                lpFile = drive.Letter + @":\", nShow = 1, fMask = 0x0000000C, // SEE_MASK_INVOKEIDLIST
            };
            return ShellExecuteEx(ref info) ? null : new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
        }

        /// <summary>Moves files/folders to the Recycle Bin.  Returns true if the shell reported success.</summary>
        public static bool MoveToRecycleBin(string[] paths, IntPtr owner, out string error)
        {
            error = paths == null || paths.Length == 0 ? null : ShellRecycle.Run(paths, owner, null);
            return error == null;
        }

        public static bool QueryRecycleBin(string root, out long bytes, out long items)
        {
            int hr;
            if (IntPtr.Size == 8)
            {
                var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
                hr = SHQueryRecycleBin(root, ref info);
                bytes = info.i64Size;
                items = info.i64NumItems;
            }
            else
            {
                var info = new SHQUERYRBINFO_X86 { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO_X86)) };
                hr = SHQueryRecycleBinX86(root, ref info);
                bytes = info.i64Size;
                items = info.i64NumItems;
            }
            return hr == 0;
        }

        [DllImport("shell32.dll")]
        static extern int SHGetSpecialFolderLocation(IntPtr owner, int folder, out IntPtr pidl);

        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(int change, uint flags, IntPtr item, IntPtr other);

        [DllImport("shell32.dll")]
        static extern void SHUpdateRecycleBinIcon();

        /// <summary>Tells Windows that items left the Recycle Bin without it: its open windows, and its icon on the desktop,
        /// which stays full until Windows is asked to look again.  That looks at the bin of every drive, so nobody waits for it.</summary>
        internal static Task BinChanged()
        {
#if TESTS
            Interlocked.Increment(ref BinChangesTold);
#endif
            BinWindowsChanged();
            return Task.Run(() => SHUpdateRecycleBinIcon());
        }

#if TESTS
        internal static int BinChangesTold;
#endif

        static void BinWindowsChanged()
        {
            const int RecycleBin = 10, UpdatedDir = 0x1000, UpdatedItem = 0x2000;
            if (SHGetSpecialFolderLocation(IntPtr.Zero, RecycleBin, out IntPtr pidl) != 0 || pidl == IntPtr.Zero) return;
            try
            {
                SHChangeNotify(UpdatedDir, 0, pidl, IntPtr.Zero);
                SHChangeNotify(UpdatedItem, 0, pidl, IntPtr.Zero);
            }
            finally { Marshal.FreeCoTaskMem(pidl); }
        }

        /// <param name="root">of one drive, or null: of all</param>
        public static bool EmptyRecycleBin(IntPtr owner, string root = null)
        {
            int hr = SHEmptyRecycleBin(owner, root, SHERB_NOCONFIRMATION | SHERB_NOSOUND);
            return hr == 0 || hr == unchecked((int)0x8000FFFF); // E_UNEXPECTED when already empty
        }
    }
}
