using System;
using System.Collections.Generic;
using System.IO;
using SpecialFolder = System.Environment.SpecialFolder;

namespace Spacetide.Core
{
    /// <summary>Guard rails for user-initiated deletion.</summary>
    public static class Safety
    {
        static readonly HashSet<string> ProtectedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static readonly string WindowsDir = InitWindowsDir();

        static string InitWindowsDir() => Environment.GetFolderPath(SpecialFolder.Windows);

        static readonly List<(string Folder, string Why)> OrganizeNever;

        static Safety()
        {
            OrganizeNever = new List<(string Folder, string Why)>(6);
            void Never(string path, string why)
            {
                if (!string.IsNullOrEmpty(path)) OrganizeNever.Add((path, why));
            }
            string AddSpecial(SpecialFolder f)
            {
                try
                {
                    string p = f == SpecialFolder.Windows ? WindowsDir : Environment.GetFolderPath(f);
                    if (!string.IsNullOrEmpty(p))
                    {
                        string trimmed = p.TrimEnd('\\');
                        ProtectedFolders.Add(trimmed);
                        return trimmed;
                    }
                }
                catch { }
                return null;
            }

            const string programs = "inside Program Files: programs expect their files where they put them";
            const string appData = "inside AppData, where programs keep their settings and data";
            AddSpecial(SpecialFolder.Windows);
            AddSpecial(SpecialFolder.System);
            AddSpecial(SpecialFolder.SystemX86);
            Never(AddSpecial(SpecialFolder.ProgramFiles), programs);
            Never(AddSpecial(SpecialFolder.ProgramFilesX86), programs);
            AddSpecial(SpecialFolder.CommonProgramFiles);
            AddSpecial(SpecialFolder.CommonProgramFilesX86);
            Never(AddSpecial(SpecialFolder.CommonApplicationData), "inside ProgramData, where programs keep their data");
            string profile = AddSpecial(SpecialFolder.UserProfile);
            Never(AddSpecial(SpecialFolder.ApplicationData), appData);
            Never(AddSpecial(SpecialFolder.LocalApplicationData), appData);
            AddSpecial(SpecialFolder.Desktop);
            AddSpecial(SpecialFolder.MyDocuments);
            AddSpecial(SpecialFolder.MyPictures);
            AddSpecial(SpecialFolder.MyMusic);
            AddSpecial(SpecialFolder.MyVideos);
            AddSpecial(SpecialFolder.StartMenu);
            AddSpecial(SpecialFolder.Programs);
            AddSpecial(SpecialFolder.Startup);
            AddSpecial(SpecialFolder.Fonts);

            var profileSubs = new[] { "Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos", "AppData", "OneDrive" };
            var profileRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(profile))
            {
                string users = Path.GetDirectoryName(profile);
                if (!string.IsNullOrEmpty(users)) ProtectedFolders.Add(users.TrimEnd('\\'));
                ProtectedFolders.Add(Path.Combine(profile, "Downloads"));
                string settings = Path.Combine(profile, "AppData");
                ProtectedFolders.Add(settings);
                Never(settings, appData);
                ProtectedFolders.Add(Path.Combine(profile, "OneDrive"));
                profileRoots.Add(profile);
            }
            // every account's profile, not only this one's: a copy started with another administrator's name ("Restart
            // as administrator" on a standard account) has that administrator's folders above, and the person's own
            // would otherwise be no better kept than any other folder
            foreach (string other in Profiles())
            {
                ProtectedFolders.Add(other);
                profileRoots.Add(other);
                foreach (string sub in profileSubs)
                    ProtectedFolders.Add(Path.Combine(other, sub));
            }

            // and each as its drive has it, where a link is on the way to it (Documents moved to another drive and
            // linked back): a scan of that drive finds it under that path.
            // List each profile directory once to avoid probing eight mostly absent subfolders per account.
            var resolvedByParent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in profileRoots)
                ResolveProfileChildren(root, profileSubs, resolvedByParent);
            foreach (string p in new List<string>(ProtectedFolders))
            {
                if (resolvedByParent.Contains(p)) continue;
                string real = RealPath(p);
                if (real != null) ProtectedFolders.Add(real.TrimEnd('\\'));
            }
            SafetyFast.Ready = true;
        }

        static unsafe void ResolveProfileChildren(string root, string[] subs, HashSet<string> handled)
        {
            string realRoot = RealPath(root);
            if (realRoot == null)
            {
                // Profile folder does not exist or is unreachable: mark its synthetic children handled.
                handled.Add(root);
                foreach (string sub in subs) handled.Add(Path.Combine(root, sub));
                return;
            }
            realRoot = realRoot.TrimEnd('\\');
            ProtectedFolders.Add(realRoot);
            handled.Add(root);
            if (Copy.CopyNative.OpenFolder(root, out IntPtr dir) != 0) return;
            try
            {
                const int cap = 16384;
                byte* buf = stackalloc byte[cap];
                // Only the requested children matter. A directory's attributes are always nonzero.
                var found = new uint[subs.Length];
                byte restart = 1;
                for (;;)
                {
                    int status = Native.NtQueryDirectoryFile(dir, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var io,
                        buf, cap, Native.FileFullDirectoryInformation, 0, IntPtr.Zero, restart);
                    restart = 0;
                    if (status == Native.STATUS_NO_MORE_FILES || status == Native.STATUS_NO_SUCH_FILE) break;
                    if (status != 0 || (long)io.Information == 0) return; // fall back to per-path RealPath
                    for (byte* e = buf; ; )
                    {
                        uint next = *(uint*)e;
                        uint attr = *(uint*)(e + 56);
                        int chars = *(int*)(e + 60) / 2;
                        if ((attr & Native.FILE_ATTRIBUTE_DIRECTORY) != 0 && chars > 0)
                        {
                            char* text = (char*)(e + 68);
                            string name = null;
                            for (int i = 0; i < subs.Length; i++)
                            {
                                string sub = subs[i];
                                if (sub.Length != chars) continue;
                                // Reject a different ASCII initial before allocating a name. Compare the rest normally.
                                if ((*text | sub[0]) < 128 && (*text | 32) != (sub[0] | 32)) continue;
                                name ??= new string(text, 0, chars);
                                if (string.Equals(sub, name, StringComparison.OrdinalIgnoreCase)) found[i] = attr;
                            }
                        }
                        if (next == 0) break;
                        e += next;
                    }
                }
                for (int i = 0; i < subs.Length; i++)
                {
                    string sub = subs[i];
                    string child = Path.Combine(root, sub);
                    handled.Add(child);
                    uint attr = found[i];
                    if (attr == 0) continue;
                    if ((attr & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0)
                    {
                        string real = RealPath(child);
                        if (real != null) ProtectedFolders.Add(real.TrimEnd('\\'));
                    }
                    else
                    {
                        ProtectedFolders.Add(Path.Combine(realRoot, sub));
                    }
                }
            }
            finally { Native.NtClose(dir); }
        }

#if TESTS   // the developer copy only: its tests add a made-up profile folder, and take it out again
        internal static HashSet<string> Protected => ProtectedFolders;
#endif

        /// <summary>The profile folder of every account Windows keeps one for on this PC (ProfileList in HKLM).</summary>
        internal static List<string> Profiles() => SafetyFast.Profiles();

        // ------------------------------------------------------------------ one place under two paths

        /// <summary>
        /// A file's or folder's path as the drive it is on has it, with every junction, link and "subst" letter on
        /// the way followed.  Null when it is not there or cannot be asked - and for anything not on a drive of this
        /// PC, which is never opened to find out: a network may not answer, and a Linux distro would be started.
        /// </summary>
        internal static string RealPath(string path) => SafetyFast.RealPath(path);

        static readonly Dictionary<string, string> MappedRoots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static DateTime _mappedRootsAt;

        /// <summary>
        /// Whether a path on a mapped network letter (Z:\Films\a.mkv) is the place Windows names for an open file there:
        /// it names that by the server (\\?\UNC\nas\media\Films\a.mkv), never by the letter, so the two never compared
        /// equal and nothing on a mapped drive could be deleted.  The letter's own place is asked of the network here,
        /// once a minute at most - a file on that drive is open at this point, so it does answer.
        /// </summary>
        internal static bool IsOnMappedDrive(string path, string final)
        {
            try
            {
                if (path.Length < 4 || path[1] != ':' || path[2] != '\\' || Native.GetDriveTypeW(path.Substring(0, 3)) != 4) return false;
                string letter = path.Substring(0, 3), root;
                lock (MappedRoots)
                {
                    if ((DateTime.UtcNow - _mappedRootsAt).Duration().TotalSeconds > 60)
                    {
                        MappedRoots.Clear();
                        _mappedRootsAt = DateTime.UtcNow;
                    }
                    if (!MappedRoots.TryGetValue(letter, out root))
                    {
                        using (var h = Native.CreateFileW(@"\\?\" + letter, 0, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero))
                        {
                            root = h.IsInvalid ? null : Native.FinalPath(h)?.TrimEnd('\\');
                        }
                        MappedRoots[letter] = root;
                    }
                }
                return root != null && string.Equals(final, root + path.Substring(2), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        static readonly Dictionary<string, string> RealStarts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static DateTime _realStartsAt;

        /// <summary>
        /// A scanned item's path as its drive has it, when the scan was started through a link or a "subst" letter -
        /// every path in such a scan begins with that way in, and what is on record (a distro's disk, a profile
        /// folder) is known by the other.  Null when the scan's own paths are the drive's.  (Nothing below where a
        /// scan starts is reached through a link: scans do not follow them.)
        /// </summary>
        internal static string RealOf(FileTree t, int id, string path)
        {
            string start = t.RootPath;
            if (t.IsSet)
            {
                // a scan of several places: the one this is in
                int top = id;
                while (top >= 0 && t.Parent[top] != t.Root) top = t.Parent[top];
                if (top < 0) return null;
                start = t.GetPath(top);
            }
            start = start.TrimEnd('\\');
            if (start.Length < 2 || path.Length < start.Length) return null;
            string real;
            lock (RealStarts)
            {
                // asked once a minute at most: the check before a delete asks for every item picked
                if ((DateTime.UtcNow - _realStartsAt).Duration().TotalSeconds > 60)
                {
                    RealStarts.Clear();
                    _realStartsAt = DateTime.UtcNow;
                }
                if (!RealStarts.TryGetValue(start, out real))
                {
                    real = RealPath(start.Length == 2 ? start + "\\" : start)?.TrimEnd('\\');
                    if (string.Equals(real, start, StringComparison.OrdinalIgnoreCase)) real = null;
                    RealStarts[start] = real;
                }
            }
            return real == null ? null : real + path.Substring(start.Length);
        }

        /// <summary>Whether a file or folder lies somewhere inside a folder (the folder itself does not).  Nothing is
        /// made to find out: the check before a delete asks it for every item picked.</summary>
        internal static bool Holds(string folder, string inside) => SafetyFast.Holds(folder, inside);

        // ------------------------------------------------------------------ renaming and moving (Organize)

        /// <summary>
        /// Why a file may not be moved by the organize tools, or a folder not be moved into (null: allowed).
        /// Unlike deleting, a whole place is out of bounds - Windows, Program Files, ProgramData, AppData and the folder
        /// of every installed app and game - because programs expect their files to stay where they put them.  The
        /// user's own folders (Downloads, Desktop, Documents...) are what the tools are for.
        /// </summary>
        public static string CannotOrganize(string path, IEnumerable<(string Folder, string Name)> appFolders = null)
        {
            string reason = CannotRenameFile(path);
            if (reason != null) return reason;
            foreach (var (folder, why) in OrganizeNever)
                if (IsUnder(path, folder)) return why;
            if (appFolders != null)
                foreach (var (folder, name) in appFolders)
                    if (!string.IsNullOrEmpty(folder) && PathScope.Trimmed(folder) > 3 && IsUnder(path, folder))
                        return string.Format(SafetyReasons.InsideApp, name);
            return null;
        }

        // A rename stays in the same directory. An installation or profile protects its own
        // location, while the OS, its managed trees and virtual disks still need full protection.
        internal static string CannotRenameFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return "no path";
            if (IgnoredPaths.Current.Hides(path)) return IgnoredPaths.Reason;
            string linux = Wsl.WhyNotOrganized(path);
            if (linux != null) return linux;
            if (IsUnder(path, WindowsDir)) return "inside the Windows folder";
            int rootLen = SafetyFast.RootLength(path);
            if (rootLen > 0 && path.Length > rootLen)
            {
                int slash = path.IndexOf('\\', rootLen);
                int topLen = (slash < 0 ? path.Length : slash) - rootLen;
                if (topLen > 0 && SafetyFast.MatchesProtectedRoot(path, rootLen, topLen))
                    return string.Format(SafetyReasons.ManagedPlace, path.Substring(rootLen, topLen));
            }
            return null;
        }

        internal static string CannotRenameFolder(string path)
        {
            string why = CannotRenameFile(path);
            if (why != null) return why;
            if (ScanSet.IsDriveRoot(path)) return "This is a whole drive, not a folder.";
            return WhyKept(path, true);
        }

        // One lookup per folder, including when adding a large tree. Index just the installation
        // and its ancestors. Renaming anything further down keeps the installation in place.
        internal static Func<string, string> RenameFolderCheck(IEnumerable<(string Folder, string Name)> apps)
        {
            var kept = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (folder, name) in apps)
            {
                if (string.IsNullOrEmpty(folder) || PathScope.Trimmed(folder) <= 3) continue;
                string path = folder.TrimEnd('\\');
                kept[path] = string.Format(SafetyReasons.Installation, name);
                for (int i = path.LastIndexOf('\\'); i > 2; i = path.LastIndexOf('\\', i - 1))
                {
                    string parent = path.Substring(0, i);
                    if (kept.ContainsKey(parent)) break;
                    kept.Add(parent, string.Format(SafetyReasons.HoldsInstallation, name));
                }
            }
            return path => CannotRenameFolder(path) ?? (kept.TryGetValue(path.TrimEnd('\\'), out string why) ? why : null);
        }

        /// <summary>Whether a path is a folder or inside it (a trailing \ on the folder makes no difference).  Asked of
        /// every file a plan moves, for each installed app: no text is made for it.</summary>
        public static bool IsUnder(string path, string folder) => PathScope.IsUnder(path, folder);

        /// <summary>Whether the user may delete/recycle a node from the explorer views.</summary>
        public static bool CanDelete(FileTree t, int id, out string reason) => CanDelete(t, id, null, out reason);

        internal static bool CanDelete(FileTree t, int id, string path, out string reason)
        {
            reason = null;
            if (t == null || (uint)id >= (uint)t.Count || !t.Has(id, NodeFlags.Exists) || !t.IsAlive(id))
            { reason = "The item is no longer in this scan."; return false; }
            if (id == t.Root) { reason = "The scanned drive or folder itself cannot be deleted."; return false; }
            if (t.IsSet && t.Parent[id] == t.Root) { reason = "This location is part of the scan and cannot be deleted here. Open it to review its contents."; return false; }
            var f = t.Flags[id];
            if ((f & NodeFlags.Virtual) != 0) { reason = "This entry is a summary, not a real file or folder."; return false; }
            if ((f & NodeFlags.Metadata) != 0) { reason = "This is internal NTFS file-system data managed by Windows."; return false; }
            path ??= t.GetPath(id);
            bool folder = t.IsDir(id);
            reason = WhyKept(path, folder);
            if (reason == null)
            {
                // and by the path its drive has it under, when the scan was started through a link
                string real = RealOf(t, id, path);
                if (real != null) reason = WhyKept(real, folder);
            }
            return reason == null;
        }

        /// <summary>The Windows folder, or one of the files and folders Windows keeps at the top of a drive.</summary>
        internal static bool IsSystem(string path)
        {
            path = path.TrimEnd('\\');
            int start = SafetyFast.RootLength(path);
            return string.Equals(path, WindowsDir, StringComparison.OrdinalIgnoreCase) || start > 0 && path.Length > start &&
                path.IndexOf('\\', start) < 0 && SafetyFast.MatchesProtectedRoot(path, start, path.Length - start);
        }

        /// <summary>One of the folders of Windows or of a profile, such as Pictures.</summary>
        internal static bool IsMainFolder(string path) => ProtectedFolders.Contains(path.TrimEnd('\\'));

        /// <summary>Why what is at a path must not be deleted; null when it may be.</summary>
        internal static string WhyKept(string path, bool folder)
        {
            // a Linux distro: nothing inside it, and not the one file or folder on the Windows drive that it is
            if (IgnoredPaths.Current.Block(path, folder) is string ignored) return ignored;
            string linux = Wsl.WhyLeftAlone(path);
            if (linux != null) return linux;
            if (IsUnder(path, WindowsDir))
                return "Windows manages these files. Deleting them could stop Windows from working.\n\n" +
                       "Use the Cleanup page instead (temporary files, Windows Update cache, old parts of Windows updates).";
            if (ProtectedFolders.Contains(path.TrimEnd('\\')))
                return "SpaceTide protects this Windows or profile folder. Open it and select individual items inside.";
            int start = SafetyFast.RootLength(path);
            int end = path.IndexOf('\\', start);
            if (SafetyFast.MatchesProtectedRoot(path, start, (end < 0 ? path.Length : end) - start))
                return "This item is managed by Windows. See the Cleanup page for safe ways to shrink it.";
            if (!folder) return null;
            // nor a folder with one of those somewhere in it - Documents moved to another drive, the Desktop of a work
            // OneDrive, a distro's disk: it would go with the folder, picked along with it or not
            foreach (string kept in ProtectedFolders)
                if (Holds(path, kept))
                    return string.Format(SafetyReasons.HoldsKept, kept);
            return Wsl.WhyHolderLeftAlone(path);
        }
    }

    // Separate class so reading Ready or running the zero-shell pre-check never
    // triggers Safety's Known Folder inventory before directory listing starts.
    internal static class SafetyFast
    {
        internal static volatile bool Ready;

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
        static extern uint GetWindowsDirectoryW(System.Text.StringBuilder buffer, uint size);

        static string GetWindowsDir()
        {
            var sb = new System.Text.StringBuilder(260);
            uint n = GetWindowsDirectoryW(sb, (uint)sb.Capacity);
            return n > 0 && n < sb.Capacity ? sb.ToString().TrimEnd('\\') : Environment.GetEnvironmentVariable("SystemRoot")?.TrimEnd('\\');
        }

        internal static List<string> Profiles()
        {
            var list = new List<string>();
            try
            {
                using (var machine = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine,
                           Environment.Is64BitOperatingSystem ? Microsoft.Win32.RegistryView.Registry64 : Microsoft.Win32.RegistryView.Default))
                using (var key = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList"))
                {
                    if (key == null) return list;
                    foreach (string account in key.GetSubKeyNames())
                        try
                        {
                            using (var one = key.OpenSubKey(account))
                                if (one?.GetValue("ProfileImagePath") is string path && path.Trim().Length > 3)
                                    list.Add(Environment.ExpandEnvironmentVariables(path.Trim()).TrimEnd('\\'));
                        }
                        catch { }
                }
            }
            catch { }
            return list;
        }

        // Zero-shell mirror of Safety's protected roots so cross-drive moves can start copying
        // without blocking on shell32.dll load. Full SHGetKnownFolderPath verification still
        // completes before any original is removed; any possible match falls back synchronously.
        static readonly object FastGate = new object();
        static string[] _neverUnder, _exactOrHeld;

        static void LoadFastSets(out string[] neverUnder, out string[] exactOrHeld)
        {
            neverUnder = System.Threading.Volatile.Read(ref _neverUnder);
            exactOrHeld = System.Threading.Volatile.Read(ref _exactOrHeld);
            if (neverUnder != null && exactOrHeld != null) return;
            lock (FastGate)
            {
                if (_neverUnder != null && _exactOrHeld != null) { neverUnder = _neverUnder; exactOrHeld = _exactOrHeld; return; }
                var never = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var exact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void Add(HashSet<string> set, string value)
                {
                    if (string.IsNullOrWhiteSpace(value)) return;
                    string p = Environment.ExpandEnvironmentVariables(value.Trim()).TrimEnd('\\');
                    if (p.Length >= 3) set.Add(p);
                }
                Add(never, GetWindowsDir());
                foreach (string env in new[] { "ProgramFiles", "ProgramFiles(x86)", "CommonProgramFiles", "CommonProgramFiles(x86)", "ProgramData", "APPDATA", "LOCALAPPDATA" })
                    Add(never, Environment.GetEnvironmentVariable(env));
                string userProfile = Environment.GetEnvironmentVariable("USERPROFILE");
                Add(exact, userProfile);
                if (!string.IsNullOrEmpty(userProfile))
                {
                    Add(exact, Path.GetDirectoryName(userProfile.TrimEnd('\\')));
                    Add(never, Path.Combine(userProfile.TrimEnd('\\'), "AppData"));
                }
                try
                {
                    using (var hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine,
                               Environment.Is64BitOperatingSystem ? Microsoft.Win32.RegistryView.Registry64 : Microsoft.Win32.RegistryView.Default))
                    {
                        using (var cv = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion"))
                            if (cv != null)
                                foreach (string name in new[] { "ProgramFilesDir", "ProgramFilesDir (x86)", "CommonFilesDir", "CommonFilesDir (x86)" })
                                    if (cv.GetValue(name) is string v) Add(never, v);
                        using (var common = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                            if (common != null)
                                foreach (string name in common.GetValueNames())
                                    if (common.GetValue(name) is string v)
                                    {
                                        Add(exact, v);
                                        if (string.Equals(name, "Common AppData", StringComparison.OrdinalIgnoreCase)) Add(never, v);
                                    }
                    }
                }
                catch { }
                try
                {
                    foreach (string subKey in new[]
                    {
                        @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
                        @"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders"
                    })
                    using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(subKey))
                        if (key != null)
                            foreach (string name in key.GetValueNames())
                                if (name.Length > 0 && name[0] != '!' && key.GetValue(name) is string v)
                                {
                                    Add(exact, v);
                                    if (string.Equals(name, "AppData", StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(name, "Local AppData", StringComparison.OrdinalIgnoreCase))
                                        Add(never, v);
                                }
                }
                catch { }
                var profileSubs = new[] { "Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos", "AppData", "OneDrive" };
                foreach (string profile in Profiles())
                {
                    Add(exact, profile);
                    Add(exact, Path.GetDirectoryName(profile));
                    Add(never, Path.Combine(profile, "AppData"));
                    foreach (string sub in profileSubs) Add(exact, Path.Combine(profile, sub));
                }
                foreach (string p in never) exact.Add(p);
                neverUnder = new string[never.Count]; never.CopyTo(neverUnder);
                exactOrHeld = new string[exact.Count]; exact.CopyTo(exactOrHeld);
                System.Threading.Volatile.Write(ref _neverUnder, neverUnder);
                System.Threading.Volatile.Write(ref _exactOrHeld, exactOrHeld);
            }
        }

        // Returns true only when every source is a verified non-reparse path disjoint from all
        // known system, profile, shell-folder and WSL roots. Any possible match or WSL block
        // returns false so CopyPlan.Make blocks or runs full Safety synchronously.
        internal static bool PreCheckSafeToDefer(List<(string Path, bool Folder, bool VerifiedLocal)> items, out string immediateBlock)
        {
            immediateBlock = null;
            LoadFastSets(out string[] neverUnder, out string[] exactOrHeld);
            for (int i = 0; i < items.Count; i++)
            {
                var (path, folder, local) = items[i];
                if (IgnoredPaths.Current.Block(path, folder) is string ignored)
                {
                    immediateBlock = string.Format(SafetyReasons.NotMoved, ignored) + "\n" + path;
                    return false;
                }
                if (Wsl.WhyNotOrganized(path) is string linux)
                {
                    immediateBlock = string.Format(SafetyReasons.NotMovedIt, linux) + "\n" + path;
                    return false;
                }
                if (Wsl.WhyLeftAlone(path) != null || (folder && Wsl.WhyHolderLeftAlone(path) != null))
                {
                    immediateBlock = "This item cannot be moved. Windows or a program needs it" + (folder ? ", or something inside it," : "") + " in its current place.\n" + path;
                    return false;
                }
                if (!local) return false;
                string trimmed = path.TrimEnd('\\');
                for (int k = 0; k < neverUnder.Length; k++)
                    if (PathScope.IsUnder(path, neverUnder[k])) return false;
                for (int k = 0; k < exactOrHeld.Length; k++)
                {
                    string p = exactOrHeld[k];
                    if (string.Equals(trimmed, p, StringComparison.OrdinalIgnoreCase) || (folder && Holds(path, p)))
                        return false;
                }
            }
            return true;
        }

        internal static string RealPath(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || path.Length < 3 || path[1] != ':' || path[2] != '\\' || Native.GetDriveTypeW(path.Substring(0, 3)) == 4) return null;
                // opened for nothing but its name: a running distro's disk, or a file in use, stays as it is
                using (var h = Native.CreateFileW(@"\\?\" + path, 0, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero))
                {
                    if (h.IsInvalid) return null;
                    string real = Native.FinalPath(h);
                    return real != null && real.Length > 6 && real.StartsWith(@"\\?\", StringComparison.Ordinal) && real[5] == ':' ? real.Substring(4) : null;
                }
            }
            catch { return null; }
        }

        internal static bool Holds(string folder, string inside)
        {
            int n = folder.Length;
            while (n > 0 && folder[n - 1] == '\\') n--;
            return n > 0 && inside.Length > n && inside[n] == '\\' && string.Compare(inside, 0, folder, 0, n, StringComparison.OrdinalIgnoreCase) == 0;
        }

        static readonly string[] ProtectedRootList =
        {
            "System Volume Information", "$Recycle.Bin", "Recovery", "Boot", "$WinREAgent", "Config.Msi", "Documents and Settings",
            "pagefile.sys", "hiberfil.sys", "swapfile.sys", "bootmgr", "BOOTNXT", "$SysReset", "$Windows.~BT", "$Windows.~WS", "Windows.old",
        };

        internal static int RootLength(string path)
        {
            if (path.Length >= 3 && (uint)((path[0] | 32) - 'a') <= 25 && path[1] == ':' && path[2] == '\\') return 3;
            return Path.GetPathRoot(path)?.Length ?? 0;
        }

        internal static bool MatchesProtectedRoot(string path, int start, int length)
        {
            var list = ProtectedRootList;
            for (int i = 0; i < list.Length; i++)
            {
                string item = list[i];
                if (item.Length == length && string.Compare(path, start, item, 0, length, StringComparison.OrdinalIgnoreCase) == 0)
                    return true;
            }
            return false;
        }

        // Fast zero-shell check used while Safety and WSL initialize in the background.
        // Avoids registry and filesystem probes on the main thread; callers still run full WhyNotMoved.
        internal static string QuickMoveBlock(string path, bool folder)
        {
            if (string.IsNullOrEmpty(path)) return "This is not a path.";
            if (IgnoredPaths.Current.Block(path, folder) is string ignored) return ignored;
            if (Wsl.TryParse(path, out string distro, out _))
                return string.Format(SafetyReasons.InsideDistro, distro);
            string win = Environment.GetEnvironmentVariable("SystemRoot");
            if (!string.IsNullOrEmpty(win) && PathScope.IsUnder(path, win))
                return "It is inside the Windows folder.";
            int rootLen = RootLength(path);
            if (rootLen > 0 && path.Length > rootLen)
            {
                int slash = path.IndexOf('\\', rootLen);
                int topLen = (slash < 0 ? path.Length : slash) - rootLen;
                if (topLen > 0 && MatchesProtectedRoot(path, rootLen, topLen))
                    return string.Format(SafetyReasons.ItIsManagedPlace, path.Substring(rootLen, topLen));
            }
            return null;
        }
    }

    /// <summary>
    /// The reasons above in the reader's language, for the UI to show (Core stays in English: <c>Words</c> is the UI's).
    /// Fixed reasons are looked up as they are; those with a name or a place in them by their template; a reason of
    /// several lines line by line.  Apart from <see cref="Safety"/>, so that it never starts its folder inventory.
    /// The UI adds the templates of the file tools' own reasons (copy, rename, move) to these.
    /// </summary>
    public static class SafetyReasons
    {
        internal const string InsideApp = "inside {0}'s folder: the program needs its files in their current location";
        internal const string ManagedPlace = "a location managed by Windows ({0})";
        internal const string Installation = "This is the installation folder for {0}.";
        internal const string HoldsInstallation = "This folder contains {0}'s installation.";
        internal const string HoldsKept = "This folder contains a Windows system or profile folder ({0}), which would be removed too. Look inside the folder for other large items.";
        internal const string NotMovedIt = "This item cannot be moved. It is {0}.";
        internal const string NotMoved = "This item cannot be moved. {0}";
        internal const string InDistro = "inside the Linux distro {0}, which SpaceTide can only read";
        internal const string InDistro1 = "inside the Linux distro {0}, whose files should only be changed from Linux";
        internal const string DistroDisk = "the virtual disk of the Linux distro {0}, which contains all of its files";
        internal const string DockerDisk = "the virtual disk with Docker Desktop's images and containers";
        internal const string InsideDistro = "It is inside the Linux distro {0}, which SpaceTide can only read.";
        internal const string ItIsManagedPlace = "It is a location managed by Windows ({0}).";
        // a distro's name is {0} and, where it is said twice, {1} as well
        internal const string InWslDistro = "This is inside the Linux distro {0} (WSL), which SpaceTide can only read. Linux has its own file permissions, and nothing deleted there goes to the Recycle Bin. Change it from Linux.";
        internal const string WholeWslDistro = "This file is the virtual disk of the Linux distro {0} (WSL) and contains all of its files. To remove the distro, use \"wsl --unregister {1}\"; to see what is in it, use its card on Overview.";
        internal const string InWsl1Distro = "This is inside the Linux distro {0} (WSL 1). Its files have Linux metadata, which is lost when they are changed from Windows. Change it from Linux.";
        internal const string HoldsWslDistro = "This folder contains the Linux distro {0} (WSL), which would be removed too. To remove the distro, use \"wsl --unregister {1}\". Look inside the folder for other large items.";
        internal const string NotVerified = "Could not verify the contents of {0}";
        internal const string CouldNotRead = "Could not read {0}";

        // (in this order: the longer start first; true where {0} is itself a reason to put into words)
        static readonly (string Template, bool Nested)[] Templates =
        {
            (InsideApp, false), (ManagedPlace, false), (InDistro, false), (InDistro1, false), (DistroDisk, false), (Installation, false), (HoldsInstallation, false), (HoldsKept, false),
            (NotMovedIt, true), (NotMoved, true), (InsideDistro, false), (ItIsManagedPlace, false),
            (InWslDistro, false), (WholeWslDistro, false), (InWsl1Distro, false), (HoldsWslDistro, false), (NotVerified, false), (CouldNotRead, false),
        };

        public static string Say(string reason, Func<string, string> say) => Say(reason, say, null);

        /// <summary>The same, with more templates: {0} (and {1} after it) stand for what was put in; where Nested is
        /// true, what was put in is itself a reason (or Windows' own words, which stay as they are).</summary>
        internal static string Say(string reason, Func<string, string> say, (string Template, bool Nested)[] more)
        {
            if (string.IsNullOrEmpty(reason) || say == null) return reason;
            if (reason.IndexOf('\n') >= 0)
            {
                var lines = reason.Split('\n');
                for (int i = 0; i < lines.Length; i++) lines[i] = Say(lines[i], say, more);
                return string.Join("\n", lines);
            }
            string fixedText = say(reason);
            if (!ReferenceEquals(fixedText, reason) && fixedText != reason) return fixedText;
            for (int list = 0; list < 2; list++)
                foreach (var (template, nested) in list == 0 ? Templates : more ?? Array.Empty<(string Template, bool Nested)>())
                {
                    if (!Match(reason, template, out string first, out string second)) continue;
                    if (nested)
                    {
                        first = Say(first, say, more);
                        if (second != null) second = Say(second, say, more);
                    }
                    return string.Format(say(template), first, second);
                }
            return reason;
        }

        /// <summary>What was put into a reason made from this template; null when it is another one.</summary>
        internal static string Within(string reason, string template) => reason != null && Match(reason, template, out string first, out _) ? first : null;

        static bool Match(string text, string template, out string first, out string second)
        {
            first = second = null;
            int a = template.IndexOf("{0}", StringComparison.Ordinal), b = template.IndexOf("{1}", StringComparison.Ordinal);
            string head = template.Substring(0, a);
            string middle = b < 0 ? null : template.Substring(a + 3, b - a - 3);
            string tail = template.Substring((b < 0 ? a : b) + 3);
            if (text.Length <= head.Length + tail.Length + (middle?.Length ?? 0) || !text.StartsWith(head, StringComparison.Ordinal) ||
                !text.EndsWith(tail, StringComparison.Ordinal)) return false;
            string inside = text.Substring(head.Length, text.Length - head.Length - tail.Length);
            if (middle == null)
            {
                first = inside;
                return true;
            }
            int at = inside.IndexOf(middle, StringComparison.Ordinal);
            if (at <= 0 || at + middle.Length >= inside.Length) return false;
            first = inside.Substring(0, at);
            second = inside.Substring(at + middle.Length);
            return true;
        }
    }

    // A plain path comparison does not need the profile and protected-folder inventory.
    internal static class PathScope
    {
        internal static bool IsUnder(string path, string folder)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(folder)) return false;
            int n = Trimmed(folder);
            return path.Length >= n && string.Compare(path, 0, folder, 0, n, StringComparison.OrdinalIgnoreCase) == 0 &&
                   (path.Length == n || path[n] == '\\');
        }

        /// <summary>The length of a folder's path without the \ at its end.</summary>
        internal static int Trimmed(string folder)
        {
            int n = folder.Length;
            while (n > 0 && folder[n - 1] == '\\') n--;
            return n;
        }
    }
}
