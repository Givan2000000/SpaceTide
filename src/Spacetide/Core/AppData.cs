using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spacetide.Core
{
    /// <summary>
    /// Installed and portable packages share one local profile per Windows user. The
    /// environment override isolates developer runs, including the native Paste worker.
    /// </summary>
    public static class AppData
    {
        public const string PortableMarker = "portable.txt", PortableFolder = "Data";
        public const string PreferencesFile = "SpaceTide.preferences.ini";

        public static string Dir
        {
            get
            {
                string custom = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
                if (string.IsNullOrWhiteSpace(custom)) return Path.Combine(LocalFolder(), "SpaceTide");
                try { return Path.GetFullPath(custom.Trim()); }
                catch { return custom.Trim(); }
            }
        }

#if NATIVE_PASTE
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern unsafe int RegGetValueW(IntPtr key, string path, string name, uint kind, IntPtr type, char* text, ref int bytes);

        static string local;

        // The library of Windows' own function for it takes longer to load than a small file to copy. The answer it
        // gives is in the registry: once SpaceTide's folder is found there, nothing more is asked.
        internal static unsafe string LocalFolder()
        {
            if (local != null) return local;
            const int HKEY_CURRENT_USER = unchecked((int)0x80000001), most = 1024;
            const uint RRF_RT_REG_SZ = 2;     // (the names of folders in it are filled in)
            char* text = stackalloc char[most];
            int bytes = most * sizeof(char);
            string folder = RegGetValueW(new IntPtr(HKEY_CURRENT_USER), @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
                "Local AppData", RRF_RT_REG_SZ, IntPtr.Zero, text, ref bytes) == 0 ? new string(text) : "";
            return local = Path.IsPathFullyQualified(folder) && Directory.Exists(Path.Combine(folder, "SpaceTide"))
                ? folder : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }
#else
        static string LocalFolder() => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#endif

        /// <summary>An old portable profile is an optional import source only.
        /// Never create it or use it to infer this PC's settings or history.</summary>
        public static string Portable => PortableDir(AppDomain.CurrentDomain.BaseDirectory);

        public static string PortableDir(string programFolder)
        {
            try
            {
                if (string.IsNullOrEmpty(programFolder) || !File.Exists(Path.Combine(programFolder, PortableMarker))) return null;
                string data = Path.Combine(Path.GetFullPath(programFolder), PortableFolder);
                return Directory.Exists(data) && (File.GetAttributes(data) & FileAttributes.ReparsePoint) == 0 ? data : null;
            }
            catch { return null; }
        }

        // A copied preferences file also works beside the EXE without the original ZIP's marker.
        // Keep isolated test runs independent of either file.
        internal static string PortablePreferences =>
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPACETIDE_DATA"))
            ? PreferencesPath(AppContext.BaseDirectory) : null;

        internal static string PreferencesPath(string programFolder)
        {
            string file = Path.Combine(programFolder, PreferencesFile);
            return File.Exists(file) || File.Exists(Path.Combine(programFolder, PortableMarker)) ? file : null;
        }

        // Legacy settings may include paths and Windows choices. Offer a filtered import only.
        internal static string FirstPreferences(string programFolder, string localFolder)
        {
            try
            {
                if (File.Exists(Path.Combine(localFolder, "settings.ini"))) return null;
                string file = Path.Combine(programFolder, PreferencesFile);
                if (!File.Exists(file))
                {
                    string legacy = PortableDir(programFolder);
                    if (legacy == null) return null;
                    file = Path.Combine(legacy, "settings.ini");
                }
                return File.Exists(file) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0 ? file : null;
            }
            catch { return null; }
        }

        public static string Sub(string name) => Path.Combine(Dir, name);

        // ------------------------------------------------------------------ while deleted files are looked for

        static readonly object holdLock = new object();
        static readonly List<WriteHold> holds = new List<WriteHold>();

        /// <summary>
        /// While SpaceTide looks for deleted files on a drive it writes nothing of its own there: a saved scan, a
        /// snapshot, the run history or the settings would go into the drive's free space, where the deleted files are.
        /// Recover holds the drives it searches from the search until the page lets go of it.  What would have been
        /// saved on a held drive is left unsaved (the next scan makes it again), and the settings are saved once the hold
        /// ends.  Another SpaceTide and the background follower see the hold through a named event, so telling them
        /// writes nothing to any drive either.
        /// </summary>
        public static IDisposable HoldWrites(IEnumerable<string> volumeRoots)
        {
            var hold = new WriteHold(volumeRoots.Select(RootOf).Where(r => r != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
            lock (holdLock) holds.Add(hold);
            return hold;
        }

        /// <summary>True while the drive holding the data folder is searched for deleted files, by this SpaceTide or another.</summary>
        public static bool WritesHeld => IsHeld(Dir);

        /// <summary>True while the drive holding <paramref name="path"/> is searched for deleted files, by this SpaceTide or another.</summary>
        public static bool IsHeld(string path) => IsHeldRoot(RootOf(path));

        /// <summary>The same for a drive whose root is already known ("C:\"): asking for it is the slower part.</summary>
        internal static bool IsHeldRoot(string volumeRoot)
        {
            if (string.IsNullOrEmpty(volumeRoot)) return false;
            string root = HoldRoot(volumeRoot);
            lock (holdLock)
                foreach (var hold in holds)
                    foreach (string other in hold.Roots)
                        if (string.Equals(root, other, StringComparison.OrdinalIgnoreCase)) return true;
            try
            {
                if (!EventWaitHandle.TryOpenExisting(EventName(root), out var held)) return false;
                held.Dispose();
                return true;
            }
            catch (UnauthorizedAccessException) { return true; }   // held by a SpaceTide running as administrator
            catch { return false; }
        }

        /// <summary>True when the data folder is on the drive whose root is <paramref name="volumeRoot"/>.</summary>
        public static bool IsOnDrive(string volumeRoot)
        {
            string root = RootOf(volumeRoot);
            return root != null && string.Equals(root, RootOf(Dir), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Raised (on the thread that let go) when a hold of this SpaceTide ends; what waited may be saved now.</summary>
        public static event Action HoldEnded;

        // Avoid initializing globalization just to normalize an already canonical drive letter.
        static string HoldRoot(string root) =>
            root.Length == 3 && root[0] >= 'A' && root[0] <= 'Z' && root[1] == ':' && root[2] == '\\'
                ? root : root.TrimEnd('\\').ToUpperInvariant() + "\\";

        internal static string RootOf(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) return null;
                string root = VolumeInfo.GetVolumeRoot(Path.GetFullPath(path));
                return string.IsNullOrEmpty(root) ? null : HoldRoot(root);
            }
            catch { return null; }
        }

        /// <summary>The name of the event that says a drive is held: "Local\Spacetide.Recovering.C_" for C:\.</summary>
        internal static string EventName(string root)
        {
            var name = root.ToCharArray();
            for (int i = 0; i < name.Length; i++)
                if (!char.IsLetterOrDigit(name[i])) name[i] = '_';
            return @"Local\Spacetide.Recovering." +
#if TESTS
                Environment.GetEnvironmentVariable("SPACETIDE_HOLDS") +   // (rounds of tests side by side do not hold each other's drives)
#endif
                new string(name);
        }

        sealed class WriteHold : IDisposable
        {
            internal readonly List<string> Roots;
            readonly List<EventWaitHandle> _events = new List<EventWaitHandle>();
            int _disposed;

            internal WriteHold(List<string> roots)
            {
                Roots = roots;
                foreach (string root in roots)
                    try { _events.Add(new EventWaitHandle(false, EventResetMode.ManualReset, EventName(root))); }
                    catch { }   // another SpaceTide already holds it, under an account this one cannot open: it stays held
            }

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
                lock (holdLock) holds.Remove(this);
                foreach (var e in _events) e.Dispose();
                try { HoldEnded?.Invoke(); } catch { }
            }
        }
    }
}
