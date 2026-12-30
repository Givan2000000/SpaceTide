using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace Spacetide.Core.Cleanup
{
    /// <summary>A folder of this PC that a rule names, and which of its files go.</summary>
    internal sealed class WinappPlace
    {
        internal string Folder;
        /// <summary>The path the list has for it, where a link on the way leads somewhere else; null where none does.</summary>
        internal string Listed;
        /// <summary>Names with * and ?; null for every file.</summary>
        internal string[] Names;
        /// <summary>Also in the folders inside.</summary>
        internal bool Inside;
        /// <summary>Folders that are empty then go too, this one with them.</summary>
        internal bool Folders;
        /// <summary>What was found there when it was last measured.</summary>
        internal long Bytes;
        internal int Files;
    }

    /// <summary>
    /// What the rules ask about this PC: whether a program is there, and where the folders are that they name.  Each folder
    /// is listed once for all the rules of a run.
    ///
    /// The rules come from the internet, so what SpaceTide keeps from every delete is kept from them too, and more than that:
    /// a rule for a whole drive, a main folder or a folder that many programs share is not followed, however it is written.
    /// </summary>
    internal sealed class WinappPlaces
    {
        readonly Dictionary<string, string[]> _known = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        readonly ConcurrentDictionary<string, string[]> _inside = new ConcurrentDictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        readonly ConcurrentDictionary<string, bool> _keys = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        readonly ConcurrentDictionary<string, string> _real = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _shared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> _never = new List<string>();
        string _packages;     // where apps from the Microsoft Store keep what is theirs

        internal WinappPlaces()
        {
            string Of(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder).TrimEnd('\\');
            string profile = Of(Environment.SpecialFolder.UserProfile), local = Of(Environment.SpecialFolder.LocalApplicationData),
                roaming = Of(Environment.SpecialFolder.ApplicationData), all = Of(Environment.SpecialFolder.CommonApplicationData);
            var programs = Both(Environment.GetEnvironmentVariable("ProgramW6432") ?? Of(Environment.SpecialFolder.ProgramFiles), Of(Environment.SpecialFolder.ProgramFilesX86));
            var common = Both(Environment.GetEnvironmentVariable("CommonProgramW6432") ?? Of(Environment.SpecialFolder.CommonProgramFiles), Of(Environment.SpecialFolder.CommonProgramFilesX86));
            Know("LocalAppData", local);
            Know("AppData", roaming);
            Know("LocalLowAppData", profile.Length > 0 ? profile + @"\AppData\LocalLow" : "");
            Know("ProgramData", all);
            Know("CommonAppData", all);
            Know("AllUsersProfile", all);
            Know("UserProfile", profile);
            Know("UserName", Environment.UserName);
            Know("Public", Environment.GetEnvironmentVariable("PUBLIC"));
            Know("WinDir", Of(Environment.SpecialFolder.Windows));
            Know("SystemRoot", Of(Environment.SpecialFolder.Windows));
            Know("SystemDrive", Environment.GetEnvironmentVariable("SystemDrive"));
            Know("Documents", Of(Environment.SpecialFolder.MyDocuments));
            Know("Music", Of(Environment.SpecialFolder.MyMusic));
            Know("Pictures", Of(Environment.SpecialFolder.MyPictures));
            Know("Video", Of(Environment.SpecialFolder.MyVideos));
            Know("Temp", Path.GetTempPath());
            Know("Tmp", Path.GetTempPath());
            Know("ProgramFiles", programs);
            Know("CommonProgramFiles", common);

            // where many programs have their folders side by side: a rule may name one of these, never all of them
            foreach (string folder in new[] { local, roaming, all, profile + @"\AppData\LocalLow" })
                foreach (string name in new[] { "", @"\Microsoft", @"\Microsoft\Windows", @"\Packages", @"\Programs", @"\Google", @"\Mozilla" }) _shared.Add(folder + name);
            _packages = local + @"\Packages";
            foreach (string folder in common) _shared.Add(folder);
            foreach (string folder in programs)
            {
                _shared.Add(folder);
                _never.Add(folder + @"\WindowsApps");
            }
            // keys and passwords, what Windows guards itself with, and what programs are repaired and removed with
            foreach (string folder in new[] { local, roaming, all })
                foreach (string name in new[] { "Crypto", "Protect", "Credentials", "Vault", "SystemCertificates", "Windows Defender", "Windows Defender Advanced Threat Protection" })
                    _never.Add(folder + @"\Microsoft\" + name);
            _never.Add(all + @"\Package Cache");
            _never.Add(AppData.Dir.TrimEnd('\\'));
            _never.Add(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));
        }

        static string[] Both(string first, string second) => new[] { first, second }.Where(folder => !string.IsNullOrEmpty(folder)).Select(folder => folder.TrimEnd('\\'))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        void Know(string name, params string[] places)
        {
            places = places.Where(place => !string.IsNullOrEmpty(place)).Select(place => place.TrimEnd('\\')).ToArray();
            if (places.Length > 0) _known[name] = places;
        }

#if TESTS
        /// <summary>For a check: these folders instead of the ones of this PC.</summary>
        internal void KnowForTest(string name, params string[] places) => _known[name] = places;
        internal void ShareForTest(string folder) => _shared.Add(folder);
        internal void PackagesForTest(string folder) => _packages = folder;
#endif

        /// <summary>A path of a list with its %names% filled in: two where a program can be in either folder for programs,
        /// none where a name is not known or the path is no plain one on a drive.</summary>
        internal string[] Filled(string path)
        {
            path = path.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
            var all = new[] { path };
            for (int round = 0; round < 4 && all.Any(one => one.IndexOf('%') >= 0); round++)
            {
                // (the two folders for programs are not of the same length: the next name is looked for in each)
                var filled = new List<string>();
                foreach (string one in all)
                {
                    int from = one.IndexOf('%'), to = one.IndexOf('%', from + 1);
                    if (from < 0) { filled.Add(one); continue; }
                    if (to < 0 || !_known.TryGetValue(one.Substring(from + 1, to - from - 1), out var places)) return new string[0];
                    foreach (string place in places) filled.Add(one.Substring(0, from) + place + one.Substring(to + 1));
                }
                all = filled.ToArray();
            }
            return all.Where(Plain).ToArray();
        }

        static bool Plain(string path)
        {
            if (path.Length < 2 || path[1] != ':' || (uint)((path[0] | 32) - 'a') > 25 || path.Length > 2 && path[2] != '\\') return false;
            if (path.IndexOf('%') >= 0 || path.IndexOf(':', 2) >= 0 || path.IndexOfAny(new[] { '<', '>', '|', '"' }) >= 0) return false;
            foreach (string part in path.Substring(2).Split('\\'))
                if (part == "." || part == "..") return false;
            return path.IndexOf(@"\\", 2, StringComparison.Ordinal) < 0;
        }

        static bool Wild(string text) => text.IndexOf('*') >= 0 || text.IndexOf('?') >= 0;

        static bool InAny(string path, string[] folders)
        {
            foreach (string folder in folders) if (Safety.IsUnder(path, folder)) return true;
            return false;
        }

        /// <summary>The folders of this PC that a path of a list means, * and ? in it filled in.  Links are not followed.</summary>
        /// <param name="without">What is in these is not looked for.</param>
        internal IEnumerable<string> Folders(string path, string[] without = null)
        {
            foreach (string one in Filled(path))
            {
                int wild = one.IndexOfAny(new[] { '*', '?' });
                if (without != null && InAny(wild < 0 ? one : one.Substring(0, one.LastIndexOf('\\', wild)), without)) continue;
                string[] parts = one.Split('\\');
                var now = new List<string> { parts[0] };
                for (int i = 1; i < parts.Length && now.Count > 0; i++)
                {
                    string part = parts[i];
                    if (!Wild(part)) { for (int k = 0; k < now.Count; k++) now[k] += "\\" + part; continue; }
                    var next = new List<string>();
                    foreach (string folder in now)
                        foreach (string name in Inside(folder))
                            if (CleanupRunner.Matches(name, part)) next.Add(folder + "\\" + name);
                    now = next;
                }
                foreach (string folder in now)
                    if ((without == null || !InAny(folder, without)) && Directory.Exists(folder.Length == 2 ? folder + "\\" : folder)) yield return folder;
            }
        }

        string[] Inside(string folder) => _inside.GetOrAdd(folder, path =>
        {
            try
            {
                return new DirectoryInfo(path + "\\").EnumerateDirectories()
                    .Where(one => (one.Attributes & FileAttributes.ReparsePoint) == 0).Select(one => one.Name).ToArray();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is ArgumentException) { return new string[0]; }
        });

        /// <summary>The rule is for something this PC has.</summary>
        internal bool Applies(WinappRule rule)
        {
            if (rule.Unknown || rule.Keys.Count + rule.Paths.Count == 0) return false;
            foreach (string path in rule.Paths) if (Exists(path)) return true;
            foreach (string key in rule.Keys) if (_keys.GetOrAdd(key, WinappRegistry.Exists)) return true;
            return false;
        }

        bool Exists(string path)
        {
            if (Folders(path).Any()) return true;
            foreach (string one in Filled(path))
            {
                int slash = one.LastIndexOf('\\');
                if (slash < 2) continue;
                string name = one.Substring(slash + 1);
                foreach (string folder in Wild(one.Substring(0, slash)) ? Folders(one.Substring(0, slash)) : new[] { one.Substring(0, slash) })
                    try
                    {
                        if (Wild(name) ? Directory.Exists(folder + "\\") && Directory.EnumerateFiles(folder + "\\", name).Any() : File.Exists(folder + "\\" + name)) return true;
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { }
            }
            return false;
        }

        /// <summary>The places of a rule that may be cleaned.  Those that SpaceTide keeps are counted instead.</summary>
        /// <param name="own">Folders that SpaceTide's own items clean.  A rule comes to nothing there (<see cref="WinappMatch.Own"/>), so they
        /// are not read for it: the Temp folder alone took longer than all the other rules together.</param>
        internal List<WinappPlace> Of(WinappRule rule, out int kept, string[] own = null)
        {
            kept = 0;
            var places = new List<WinappPlace>();
            foreach (string line in rule.Files)
            {
                string[] parts = line.Split('|');
                // (a line without names is a slip in the list: what it means is not guessed)
                if (parts.Length < 2 || parts.Length > 3 || parts[1].Trim().Length == 0) continue;
                string how = parts.Length == 3 ? parts[2].Trim() : "";
                bool self = how.Equals("REMOVESELF", StringComparison.OrdinalIgnoreCase), inside = self || how.Equals("RECURSE", StringComparison.OrdinalIgnoreCase);
                if (how.Length > 0 && !inside) continue;
                var names = parts[1].Split(';').Select(name => name.Trim()).Where(name => name.Length > 0).Select(name => name == "*.*" ? "*" : name).ToArray();
                if (names.Length == 0 || names.Any(name => name.IndexOf('\\') >= 0 || name.IndexOf('/') >= 0 || name.IndexOf('%') >= 0)) continue;
                bool refused = false;
                foreach (string folder in Folders(parts[0], own))
                {
                    var place = new WinappPlace { Folder = CleanupCatalog.Real(folder.Length == 2 ? folder + "\\" : folder), Names = names.Contains("*") ? null : names, Inside = inside, Folders = self };
                    if (place.Folder != null) place.Folder = place.Folder.Length > 3 ? place.Folder.TrimEnd('\\') : place.Folder;
                    if (place.Folder != null && !place.Folder.TrimEnd('\\').Equals(folder, StringComparison.OrdinalIgnoreCase)) place.Listed = folder;
                    if (place.Folder == null || Keeps(place)) refused = true;
                    else places.Add(place);
                }
                if (refused) kept++;
            }
            return places;
        }

        /// <summary>SpaceTide does not let the rule clean there, by its real path or by that of the list.</summary>
        internal bool Keeps(WinappPlace place) => Keeps(place, place.Folder) || place.Listed != null && Keeps(place, place.Listed);

        bool Keeps(WinappPlace place, string folder)
        {
            if (folder.Length < 3 || folder[1] != ':' || Native.GetDriveTypeW(folder.Substring(0, 3)) is 4 or 5) return true;     // (a network, a disc)
            // not one file in it may go: Windows, a Linux distro, the ignore list
            if (Safety.WhyKept((folder.Length == 3 ? folder : folder + "\\") + "a file", false) != null) return true;
            foreach (string never in _never)
                if (never.Length > 0 && (Safety.IsUnder(folder, never) || place.Inside && Safety.Holds(folder, never))) return true;
            if (HoldsUnsaved(place, folder)) return true;
            bool main = folder.Length == 3 || _shared.Contains(folder) || Safety.IsMainFolder(folder), named = place.Names != null && place.Names.All(Named);
            // of a drive, a main folder or a shared one only files by their name, and none in the folders inside
            if (main) return place.Inside || !named;
            if (place.Inside && place.Names == null && OfAnApp(folder)) return true;
            return place.Inside && Safety.WhyKept(folder, true) != null;
        }

        /// <summary>Text that nobody has saved yet: Notepad keeps its open tabs there, and PowerShell ISE its scripts.  The lists take
        /// it with the logs, under the name of the program.</summary>
        bool HoldsUnsaved(WinappPlace place, string folder)
        {
            string tabs = _packages + @"\Microsoft.WindowsNotepad_8wekyb3d8bbwe\LocalState\TabState";
            if (Safety.IsUnder(folder, tabs) || place.Inside && Safety.Holds(folder, tabs)) return true;
            string[] parts = folder.Split('\\');
            int ise = Array.FindIndex(parts, part => part.StartsWith("PowerShell_ISE", StringComparison.OrdinalIgnoreCase));
            return ise >= 0 && (place.Inside || parts.Skip(ise).Any(part => part.StartsWith("AutoSave", StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>The settings and files of an app from the Store.  Its LocalCache is no cache either where it has a Roaming or a Local
        /// folder: Windows puts there what the app believes to write to AppData.</summary>
        bool OfAnApp(string folder)
        {
            if (!Safety.IsUnder(folder, _packages)) return false;
            string[] parts = folder.Substring(_packages.Length).Trim('\\').Split('\\');
            if (parts.Length == 1) return true;
            bool Is(string name) => parts[1].Equals(name, StringComparison.OrdinalIgnoreCase);
            if (Is("LocalCache")) return parts.Length == 2 ? Directory.Exists(folder + @"\Roaming") || Directory.Exists(folder + @"\Local") :
                parts.Length == 3 && (parts[2].Equals("Roaming", StringComparison.OrdinalIgnoreCase) || parts[2].Equals("Local", StringComparison.OrdinalIgnoreCase));
            return parts.Length == 2 && (Is("LocalState") || Is("RoamingState") || Is("Settings") || Is("SystemAppData"));
        }

        /// <summary>A name that means a certain file, such as "install.log" or "ccsetup*.exe", and not a kind of files, such as "*.log".</summary>
        internal static bool Named(string pattern)
        {
            int dot = pattern.LastIndexOf('.'), letters = 0;
            for (int i = 0; i < (dot < 0 ? pattern.Length : dot); i++) if (char.IsLetterOrDigit(pattern[i])) letters++;
            return letters >= 3;
        }

        /// <summary>The path as the drive has it: the links on the way to it followed, up to the first * in it.</summary>
        string Followed(string path)
        {
            int wild = path.IndexOfAny(new[] { '*', '?' });
            for (int end = wild < 0 ? path.Length : path.LastIndexOf('\\', wild); end > 2; end = path.LastIndexOf('\\', end - 1))
                if (_real.GetOrAdd(path.Substring(0, end), Safety.RealPath) is string real) return real.TrimEnd('\\') + path.Substring(end);
            return path;
        }

        /// <summary>What the rule leaves alone, as tests of a file's path; null when a line of it is not understood.</summary>
        internal List<Func<string, string, bool>> Exceptions(WinappRule rule)
        {
            var tests = new List<Func<string, string, bool>>();
            foreach (string line in rule.Except)
            {
                string[] parts = line.Split('|');
                if (parts.Length == 0) return null;
                string kind = parts[0].Trim();
                if (kind.Equals("REG", StringComparison.OrdinalIgnoreCase)) continue;     // (WinappRegistry has these)
                bool below = kind.Equals("PATH", StringComparison.OrdinalIgnoreCase);
                if (parts.Length < 2 || parts.Length > 3 || !below && !kind.Equals("FILE", StringComparison.OrdinalIgnoreCase)) return null;
                string[] names = (parts.Length == 3 ? parts[2] : "*").Split(';').Select(name => name.Trim() == "*.*" ? "*" : name.Trim()).Where(name => name.Length > 0).ToArray();
                string[] folders = Filled(parts[1]);
                if (names.Length == 0) return null;
                foreach (string folder in folders.Concat(folders.Select(Followed)).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    // (a * may stand for several folders here: rather too much is left alone than too little)
                    string at = folder + "\\", deeper = at + "*";
                    tests.Add((where, name) => (CleanupRunner.Matches(where, at) || below && CleanupRunner.Matches(where, deeper)) && names.Any(one => CleanupRunner.Matches(name, one)));
                }
            }
            return tests;
        }
    }
}
