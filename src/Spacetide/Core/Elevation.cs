using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace Spacetide.Core
{
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    public static class Elevation
    {
        static bool? _admin;

#if NATIVE_PASTE
        [System.Runtime.InteropServices.DllImport("ntdll.dll")]
        static extern int NtQueryInformationToken(IntPtr token, int kind, out int value, int length, out int needed);
#endif

        public static bool IsAdministrator
        {
            get
            {
                if (_admin == null)
                {
#if NATIVE_PASTE
                    // (asked of ntdll, which every program has: a short paste is over before another library is loaded)
                    const int ownToken = -4, elevation = 20;
                    _admin = NtQueryInformationToken(new IntPtr(ownToken), elevation, out int elevated, sizeof(int), out _) == 0 && elevated != 0;
#else
                    try
                    {
                        using (var id = WindowsIdentity.GetCurrent())
                            _admin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                    }
                    catch { _admin = false; }
#endif
                }
                return _admin.Value;
            }
        }

        /// <summary>Windows refused for lack of rights, which an administrator may have.</summary>
        internal static bool Lacks(Exception ex) => ex is UnauthorizedAccessException || ex is Win32Exception { NativeErrorCode: 5 } || (uint)ex.HResult == 0x80070005;

        /// <summary>The same, of the words it was said in.</summary>
        internal static bool Lacks(string why) => why != null && (why.Contains("0x80070005") || why.Contains(_refused ??= new Win32Exception(5).Message.TrimEnd('.', ' ')));
        static string _refused;

        /// <summary>Whether Windows refuses this for lack of rights, of a file or folder that is there.</summary>
        /// <param name="follow">Asked of what a link leads to, not of the link.</param>
        internal static bool Refuses(string path, uint right, bool follow = false)
        {
            const int accessDenied = 5;
            if (path.Length < 3 || path[1] != ':' || Native.GetDriveTypeW(path.Substring(0, 3)) is not (2 or 3)) return false;   // removable or fixed
            using var item = Native.CreateFileW(@"\\?\" + path, right, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING,
                Native.FILE_FLAG_BACKUP_SEMANTICS | (follow ? 0 : Native.FILE_FLAG_OPEN_REPARSE_POINT), IntPtr.Zero);
            return item.IsInvalid && System.Runtime.InteropServices.Marshal.GetLastWin32Error() == accessDenied;
        }

        [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)]
        static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);

        /// <summary>
        /// True when this account is an administrator running with the usual limited rights, so that Windows only has
        /// to ask "Yes or No?" to give the app full rights.  False for a standard account (Windows would ask for an
        /// administrator's password instead) and when the app already has full rights.
        /// </summary>
        public static bool CanElevateWithConsent
        {
            get
            {
                IntPtr token = IntPtr.Zero;
                try
                {
                    if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_QUERY, out token)) return false;
                    const int TokenElevationType = 18, Limited = 3;
                    return GetTokenInformation(token, TokenElevationType, out int type, sizeof(int), out _) && type == Limited;
                }
                catch { return false; }
                finally
                {
                    if (token != IntPtr.Zero) Native.CloseHandle(token);
                }
            }
        }

        /// <summary>Whether Windows asks before it gives a program administrator rights: it can be set not to.</summary>
        internal static bool WindowsAsks => !CanElevateWithConsent ||
            !(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin", null) is int asks && asks == 0);

        /// <summary>Whether a program with administrator rights finds these paths too. A connected network drive, for one, is
        /// there only for the programs without them.</summary>
        internal static bool Sees(System.Collections.Generic.IEnumerable<string> paths)
        {
            char known = '\0';
            foreach (string path in paths)
            {
                if (path.Length < 3 || path[1] != ':') return false;
                if (path[0] == known) continue;
                string device = VolumeInfo.DeviceName(path.Substring(0, 2));
                if (device.Length == 0 || device != VolumeInfo.DeviceName(@"Global\" + path.Substring(0, 2))) return false;
                known = path[0];
            }
            return true;
        }

#if !NATIVE_PASTE
        /// <summary>Starts a program with administrator rights, for this window. Null if the user said no.</summary>
        internal static Process Start(string program, string arguments, IntPtr owner)
        {
            const int cancelled = 1223;
            try
            {
                return Process.Start(new ProcessStartInfo(program, WithSettings(WithData(arguments)))
                    { UseShellExecute = true, Verb = "runas", ErrorDialog = true, ErrorDialogParentHandle = owner });
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == cancelled) { return null; }
        }
#endif

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct SecurityAttributes
        {
            public int Length;
            public IntPtr Descriptor;
            public int Inherit;
        }

        [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string rights, int revision, out IntPtr descriptor, IntPtr size);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateMutexExW(ref SecurityAttributes attributes, string name, int flags, uint access);

        /// <summary>A lock that copies of SpaceTide with and without administrator rights share. The usual one, made with
        /// them, refuses those without.</summary>
        internal static System.Threading.Mutex SharedLock(bool own, string name, out bool created)
        {
            if (IsAdministrator && ConvertStringSecurityDescriptorToSecurityDescriptorW("D:(A;;GA;;;SY)(A;;GA;;;BA)(A;;GA;;;IU)", 1, out var rights, IntPtr.Zero))
            {
                const uint all = 0x1F0001;
                const int alreadyExists = 183;
                IntPtr handle;
                int error;
                try
                {
                    var attributes = new SecurityAttributes { Length = System.Runtime.InteropServices.Marshal.SizeOf<SecurityAttributes>(), Descriptor = rights };
                    handle = CreateMutexExW(ref attributes, name, own ? 1 : 0, all);
                    error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                }
                finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(rights); }
                if (handle != IntPtr.Zero)
                {
                    created = error != alreadyExists;
                    var made = new System.Threading.Mutex();
                    made.SafeWaitHandle.Dispose();
                    made.SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(handle, true);
                    return made;
                }
            }
            return new System.Threading.Mutex(own, name, out created);
        }

        public static string ExecutablePath => Process.GetCurrentProcess().MainModule?.FileName ?? "";

        const string DataSwitch = "--data-folder";
        internal const string AfterSwitch = "--restart-after";

        /// <summary>Windows starts a program with administrator rights without the environment of the one that asked, so
        /// a data folder of its own (SPACETIDE_DATA) goes along in the arguments; without it the new window would work
        /// with the settings and scans of the SpaceTide in use.</summary>
        internal static string WithData(string arguments) =>
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPACETIDE_DATA")) ? arguments
                : arguments + " " + DataSwitch + " " + ShellIntegration.QuoteArg(AppData.Dir);

        /// <summary>The other end of it, before anything asks for the data folder.</summary>
        internal static void TakeData(string[] args)
        {
            int at = Array.IndexOf(args, DataSwitch);
            if (at >= 0 && at + 1 < args.Length) Environment.SetEnvironmentVariable("SPACETIDE_DATA", args[at + 1]);
        }

        const string SettingsSwitch = "--settings-from";
        /// <summary>The folder of the settings to read, where another account gave the rights: those of the user who asked. That
        /// account writes its own.</summary>
        internal static string SettingsFolder;

        internal static string WithSettings(string arguments) => CanElevateWithConsent || arguments.Contains(DataSwitch) ? arguments
            : arguments + " " + SettingsSwitch + " " + ShellIntegration.QuoteArg(AppData.Dir);

        internal static void TakeSettings(string[] args)
        {
            int at = Array.IndexOf(args, SettingsSwitch);
            if (at >= 0 && at + 1 < args.Length) SettingsFolder = args[at + 1];
        }

        /// <summary>Whether what stands at <paramref name="at"/> was added by a restart, not by who started the program first.</summary>
        internal static bool Added(string[] args, int at) => args[at] == DataSwitch || args[at] == AfterSwitch;

        /// <summary>Starts a new elevated instance (UAC prompt).  Returns false if the user declined.</summary>
        public static bool RelaunchElevated(string arguments, bool restarting = false)
        {
            try
            {
                arguments = WithData(arguments);
                if (restarting)
                    using (var self = Process.GetCurrentProcess()) arguments += " " + AfterSwitch + " " + self.Id;
                var psi = new ProcessStartInfo(ExecutablePath, arguments)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                };
                Process.Start(psi)?.Dispose();
                return true;
            }
            catch (Win32Exception)
            {
                return false; // ERROR_CANCELLED: the user said no
            }
        }

        /// <summary>Starts this program again as it runs now (a new display language), the new one waiting until this one
        /// has closed. Returns false if it could not be started.</summary>
        /// <param name="beside">It opens beside this one, which stays.</param>
        public static bool Restart(string arguments, bool beside = false)
        {
            try
            {
                if (!beside) using (var self = Process.GetCurrentProcess()) arguments += " " + AfterSwitch + " " + self.Id;
                Process.Start(new ProcessStartInfo(ExecutablePath, arguments) { UseShellExecute = false })?.Dispose();
                return true;
            }
            catch (Win32Exception)
            {
                return false;
            }
        }

        // The old window can still be saving its scan when Windows starts the replacement (elevated, or in a new language).
        internal static void WaitForRestart(string[] args, Func<bool> claimed)
        {
            if (args.Length < 2 || args[args.Length - 2] != AfterSwitch ||
                !int.TryParse(args[args.Length - 1], out int pid)) return;
            try
            {
                using var self = Process.GetCurrentProcess();
                using var old = Process.GetProcessById(pid);
                if (old.Id != self.Id && old.SessionId == self.SessionId &&
                    string.Equals(old.ProcessName, self.ProcessName, StringComparison.OrdinalIgnoreCase))
                    while (!old.WaitForExit(100))
                    {
                        if (!claimed()) continue;
                        // It has saved what it had and its window's thread is over: only a drive that does not answer still keeps it.
                        old.WaitForExit(3000);
                        return;
                    }
            }
            catch (ArgumentException) { } // The original process has already exited.
            catch (InvalidOperationException) { } // It exited while the process information was being read.
        }

        public static bool TryEnablePrivilege(string privilege)
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TOKEN_ADJUST_PRIVILEGES | Native.TOKEN_QUERY, out token))
                    return false;
                if (!Native.LookupPrivilegeValueW(null, privilege, out long luid)) return false;
                var tp = new Native.TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = Native.SE_PRIVILEGE_ENABLED };
                if (!Native.AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero)) return false;
                return System.Runtime.InteropServices.Marshal.GetLastWin32Error() == 0;
            }
            catch { return false; }
            finally
            {
                if (token != IntPtr.Zero) Native.CloseHandle(token);
            }
        }
    }

    /// <summary>Real Windows version (RtlGetVersion is not affected by compatibility shims).</summary>
    public static class OsVersion
    {
        static Version _v;
        static int _build;

        public static Version Version
        {
            get
            {
                if (_v == null)
                {
                    var info = new Native.RTL_OSVERSIONINFOEX { dwOSVersionInfoSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.RTL_OSVERSIONINFOEX>() };
                    if (Native.RtlGetVersion(ref info) == 0)
                    {
                        _v = new Version(info.dwMajorVersion, info.dwMinorVersion, info.dwBuildNumber);
                        _build = info.dwBuildNumber;
                    }
                    else
                    {
                        _v = Environment.OSVersion.Version;
                        _build = _v.Build;
                    }
                }
                return _v;
            }
        }

        public static int Build { get { _ = Version; return _build; } }
        public static bool IsWindows8OrNewer => Version >= new Version(6, 2);
        public static bool IsWindows10OrNewer => Version.Major >= 10;

        public static string FriendlyName
        {
            get
            {
                var v = Version;
                if (v.Major >= 10) return (Build >= 22000 ? "Windows 11" : "Windows 10") + $" (build {Build})";
                if (v.Major == 6 && v.Minor == 3) return "Windows 8.1";
                if (v.Major == 6 && v.Minor == 2) return "Windows 8";
                if (v.Major == 6 && v.Minor == 1) return "Windows 7";
                return "Windows " + v;
            }
        }
    }
}
