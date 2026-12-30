using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Spacetide.Core;
using Spacetide.Core.Cleanup;

namespace Spacetide.Cli
{
    /// <summary>Cleaning lists in the format of winapp2.ini: how they are read, what of them is refused, that only the files
    /// go which were listed, and that registry entries come back from their backup.</summary>
    static class WinappFixtures
    {
        public static void Run(string dir, Action<bool, string> check)
        {
            Directory.CreateDirectory(dir);
            dir = CleanupCatalog.Real(dir).TrimEnd('\\');
            Reading(check);
            Places(Path.Combine(dir, "places"), check);
            Cleaning(Path.Combine(dir, "cleaning"), check);
            Linked(Path.Combine(dir, "linked"), check);
            Kept(check);
            Entries(Path.Combine(dir, "registry"), check);
            Unopened(Path.Combine(dir, "registry"), check);
        }

        static string Make(string folder, string name, int size = 100, bool now = false)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name);
            File.WriteAllBytes(path, new byte[size]);
            if (!now)
            {
                File.SetCreationTimeUtc(path, DateTime.UtcNow.AddHours(-1));
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-1));
            }
            return path;
        }

        static void Reading(Action<bool, string> check)
        {
            var list = WinappList.Read("\uFEFF; Version: 261121\r\n; a comment\r\n\r\n[First Logs *]\r\nLangSecRef=3029\r\nDetect=HKCU\\Software\\First\r\nDetectFile1=%AppData%\\First\r\n" +
                "DetectFile2=%AppData%\\Second\r\nDefault=False\r\nWarning=Careful.\r\nFileKey1=%AppData%\\First|*.log|RECURSE\r\nFileKey12=%AppData%\\First|a=b.txt\r\nExcludeKey1=FILE|%AppData%\\First\\|keep.log\r\n" +
                "RegKey1=HKCU\\Software\\First\\Recent\r\n\r\n[Second]\r\nSection=Games\r\nDetectOS=10.0|\r\nFileKey1=C:\\x|*.*\n[Third *]\nnonsense\nFileKey1=\n");
            var first = list.Rules.Count == 3 ? list.Rules[0] : new WinappRule();
            check(list.Version == "261121" && first.Name == "First Logs" && first.Section == "Google Chrome" && first.Warning == "Careful." && first.Keys.Count == 1 && first.Paths.Count == 2 &&
                first.Files.SequenceEqual(new[] { @"%AppData%\First|*.log|RECURSE", @"%AppData%\First|a=b.txt" }) && first.Except.Count == 1 && first.Registry.Count == 1 && !first.Unknown,
                "a cleaning list is read as it is written");
            check(list.Rules.Count == 3 && list.Rules[1].Section == "Games" && list.Rules[1].Unknown && !new WinappPlaces().Applies(list.Rules[1]) && list.Rules[2].Files.Count == 0,
                "a rule with a condition that is not known is left out");
            check(WinappList.Read("").Rules.Count == 0 && WinappList.Read("[").Rules.Count == 0 && WinappList.Read("=\n[]\n[ *]\nFileKey1=a|b").Rules.Count == 0, "a broken list gives no rules");
        }

        static WinappPlaces PlacesIn(string root)
        {
            var pc = new WinappPlaces();
            pc.KnowForTest("LocalAppData", root + @"\Local");
            pc.KnowForTest("AppData", root + @"\Roaming");
            pc.ShareForTest(root + @"\Local");
            pc.ShareForTest(root + @"\Roaming");
            pc.PackagesForTest(root + @"\Local\Packages");
            return pc;
        }

        static WinappRule Rule(string text) => WinappList.Read("[Rule *]\n" + text).Rules[0];

        static void Places(string root, Action<bool, string> check)
        {
            Make(root + @"\Local\One\Cache", "a.bin");
            Make(root + @"\Local\Two\Cache", "b.bin");
            Make(root + @"\Local", "stray.log");
            Make(root + @"\Local\Packages\Some.App_123\LocalState", "state.dat");
            Make(root + @"\Local\Packages\Some.App_123\LocalCache\Roaming", "settings.dat");
            Make(root + @"\Local\Packages\Some.App_123\TempState", "t.tmp");
            var pc = PlacesIn(root);
            int count(string key, out int kept) => pc.Of(Rule("FileKey1=" + key), out kept).Count;
            check(count(@"%LocalAppData%\*\Cache|*.*|RECURSE", out int none) == 2 && none == 0, "a * in a rule's folder finds each folder it can stand for");
            check(count(@"%LocalAppData%|*.*|RECURSE", out int all) == 0 && all == 1 && count(@"%LocalAppData%|*.log", out int kind) == 0 && kind == 1 &&
                count(@"%LocalAppData%|stray.log", out int named) == 1 && named == 0, "of a folder that programs share a rule can take a file by its name, never all of it or a kind of files");
            check(count(root.Substring(0, 2) + @"\|*.*|RECURSE", out int drive) == 0 && drive == 1 && count(@"%WinDir%\System32|*.*|RECURSE", out int system) == 0 && system == 1 &&
                count(@"%Documents%|*.*|RECURSE", out _) == 0 && count(@"%UserProfile%|*.*|REMOVESELF", out _) == 0, "a rule for a drive, for Windows' own files or for the folders of the account is not followed");
            check(count(@"%LocalAppData%\Packages\Some.App_*|*.*|RECURSE", out _) == 0 && count(@"%LocalAppData%\Packages\Some.App_*\LocalState|*.*|RECURSE", out _) == 0 &&
                count(@"%LocalAppData%\Packages\Some.App_*\LocalCache|*.*|RECURSE", out _) == 0 && count(@"%LocalAppData%\Packages\Some.App_*\TempState|*.*|RECURSE", out _) == 1,
                "the settings of an app from the Store are kept, its temporary files are not");
            const string Notepad = @"%LocalAppData%\Packages\Microsoft.WindowsNotepad_8wekyb3d8bbwe", Ise = @"%LocalAppData%\Microsoft_Corporation\PowerShell_ISE.exe_*";
            foreach (string folder in new[] { "TabState", "WindowState" }) Make(root + @"\Local\Packages\Microsoft.WindowsNotepad_8wekyb3d8bbwe\LocalState\" + folder, "1.bin");
            Make(root + @"\Local\Microsoft_Corporation\PowerShell_ISE.exe_x\3.0.0.0\AutoSaveFiles", "Untitled1.ps1");
            Make(root + @"\Local\Microsoft_Corporation\PowerShell_ISE.exe_x\3.0.0.0", "user.config");
            check(count(Notepad + @"\LocalState\*State|*.bin", out int tabs) == 1 && tabs == 1 && count(Notepad + @"\LocalState|*.bin|RECURSE", out _) == 0 && count(Notepad + @"\LocalState\TabState|*", out _) == 0 &&
                count(Ise + @"\*\AutoSaveFiles|*|RECURSE", out _) == 0 && count(Ise + @"\*|*.ps1|RECURSE", out _) == 0 && count(Ise + @"\*|user.config", out _) == 1,
                "what was never saved stays: the open tabs of Notepad and the scripts of PowerShell ISE");
            CleanupItem Taking(string title, string folder) => new CleanupItem { Title = title, Folders = { folder } };
            check(WinappList.IsPersonal(Taking("Garmin Express", @"C:\Users\me\Documents\Garmin\Backups\1")) && WinappList.IsPersonal(Taking("Google Chrome Web Storage", @"C:\a\b")) &&
                !WinappList.IsPersonal(Taking("OBS Studio", @"C:\ProgramData\obs-studio\shader-cache")), "a rule that takes backups or sign-ins says so, also where only its folders tell");
            check(count(@"%LocalAppData%\One\..\Two|*.*", out _) == 0 && count(@"%Nowhere%\One|*.*", out _) == 0 && count(@"\\server\share|*.*", out _) == 0 && count(@"One\Cache|*.*", out _) == 0 &&
                count(@"%LocalAppData%\One\Cache", out _) == 0 && count(@"%LocalAppData%\One\Cache|*.*|SOMETHING", out _) == 0 && count(@"%LocalAppData%\One\Cache|..\x", out _) == 0,
                "a path that is not a plain one, and a line that is not understood, are left out");
            pc.KnowForTest("Programs", @"C:\Program Files (x86)", @"C:\Program Files");
            check(pc.Filled(@"%Programs%\App\%LocalAppData%").Length == 0 && pc.Filled(@"%Programs%\App").SequenceEqual(new[] { @"C:\Program Files (x86)\App", @"C:\Program Files\App" }),
                "a name that stands for two folders is filled in for each, whatever follows it");
            check(pc.Applies(Rule(@"DetectFile=%LocalAppData%\O*")) && pc.Applies(Rule(@"DetectFile=%LocalAppData%\One\Cache\*.bin")) && !pc.Applies(Rule(@"DetectFile=%LocalAppData%\Three")) &&
                !pc.Applies(Rule(@"FileKey1=%LocalAppData%\One\Cache|*.*")), "a rule applies only where its program is found");
        }

        static void Cleaning(string root, Action<bool, string> check)
        {
            string app = root + @"\Roaming\App", old = Make(app + @"\logs\deep", "old.log", 300), kept = Make(app + @"\logs", "keep.log"), other = Make(app + @"\logs", "notes.txt"),
                owned = Make(app + @"\Cache", "own.bin", 700), gone = Make(app + @"\temp\a\b", "x.bin", 500), changed = Make(app + @"\temp", "changed.bin"), open = Make(app + @"\temp\c", "open.bin");
            var list = WinappList.Read("[App Logs *]\nDetectFile=%AppData%\\App\nFileKey1=%AppData%\\App\\logs|*.log|RECURSE\nExcludeKey1=FILE|%AppData%\\App\\logs\\|keep.log\n" +
                "[App Temp *]\nDetectFile=%AppData%\\App\nFileKey1=%AppData%\\App\\temp|*.*|REMOVESELF\n[App Cache *]\nDetectFile=%AppData%\\App\nFileKey1=%AppData%\\App\\Cache|*.*|RECURSE\n" +
                "[App Everything Old *]\nDetectFile=%AppData%\\App\nFileKey1=%AppData%\\App\\logs|old.log|RECURSE\n[Not Here *]\nDetectFile=%AppData%\\Other\nFileKey1=%AppData%\\App|*.*|RECURSE\n");
            var own = new[] { new CleanupItem { Id = "own", Folders = { app + @"\Cache" } }, new CleanupItem { Id = "seen", Action = CleanupAction.Open, Folders = { app + @"\temp\a" } } };
            var found = WinappStore.FindForTest(list, "test.ini", PlacesIn(root), own, CancellationToken.None);
            check(found.Applies == 4 && string.Join(", ", found.Items.Select(item => item.Title + " " + item.Files + " " + item.Bytes)) == "App Logs 1 300, App Temp 3 700, App Everything Old 1 300",
                "what each rule finds is counted, without what it spares and what SpaceTide's own items have (" + string.Join(", ", found.Items.Select(item => item.Title + " " + item.Files + " " + item.Bytes)) + ")");
            check(found.Items.All(item => item.Risk == Risk.Review && item.Group == "test.ini"), "no rule of a list counts as suggested");
            string same = string.Join(", ", SharedFiles.Among(found.Items).Select(one => string.Join(" + ", one.Items.Select(item => item == own[1] ? "own" : item.Title)) + " " + one.Bytes).OrderBy(one => one, StringComparer.Ordinal));
            check(same == "App Logs + App Everything Old 300, App Temp + own 500", "files that two rules name, or a rule and an item that only measures, are known (" + same + ")");
            if (found.Items.Count != 3) return;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var logs = found.Items[0].Rule.Files(seen, CancellationToken.None);
            var temp = found.Items[1].Rule.Files(seen, CancellationToken.None);
            check(logs.Count == 1 && logs[0].Path == old && found.Items[2].Rule.Files(seen, CancellationToken.None).Count == 0, "a file that two rules name counts once in a run");
            // a folder that several rules name is read once for all of them, and what each finds stays the same
            var shared = new CleanupRunner.SharedFolders(found.Items.SelectMany(item => item.Rule.Places));
            string Come(CleanupRunner.SharedFolders from) => string.Join(", ", found.Items.Select(item => item.Rule.Files(new HashSet<string>(StringComparer.OrdinalIgnoreCase), CancellationToken.None, from))
                .Select(files => string.Join(" ", Enumerable.Range(0, files.Count).Select(i => files[i].Path + "=" + files[i].Bytes))));
            string apart = Come(null), together = Come(shared), again = Come(shared);
            check(apart == together && apart == again && apart.Contains("old.log=300"), "rules that share a folder find what each finds alone (" + together + ")");
            check(File.Exists(old) && File.Exists(gone), "looking removes nothing");
            string late = Make(app + @"\temp\a", "late.bin", now: true);
            File.WriteAllBytes(changed, new byte[222]);
            CleanupRunner.Result result;
            using (new FileStream(open, FileMode.Open, FileAccess.Read, FileShare.Read)) result = temp.Clean(CancellationToken.None, new CleanupRunner.Progress());
            check(!File.Exists(gone) && !Directory.Exists(app + @"\temp\a\b") && File.Exists(late) && File.Exists(changed) && File.Exists(open) && result.Files == 1 && result.Bytes == 500 && result.Failed == 2,
                "only the files that were listed go: one that was changed, came later or is in use stays (" + result.Files + " files, " + result.Failed + " failed)");
            logs.Clean(CancellationToken.None, new CleanupRunner.Progress());
            check(!File.Exists(old) && Directory.Exists(app + @"\logs\deep") && File.Exists(kept) && File.Exists(other) && File.Exists(owned), "RECURSE leaves the folders, what a rule spares and what it does not name");
        }

        /// <summary>A program's folder moved to another place, with a link left where it was.</summary>
        static void Linked(string root, Action<bool, string> check)
        {
            string app = root + @"\Elsewhere\App";
            Make(app + @"\logs", "a.log");
            Make(app + @"\logs", "keep.log");
            Make(app + @"\saves\one", "game.sav");
            Make(root + @"\Elsewhere\Data\Microsoft\Some", "b.bin");
            Directory.CreateDirectory(root + @"\Roaming");
            Fixtures.Junction(root + @"\Roaming\App", app);
            Fixtures.Junction(root + @"\Local", root + @"\Elsewhere\Data");
            var pc = PlacesIn(root);
            pc.KnowForTest("Elsewhere", root + @"\Elsewhere");
            string Found(string rule) => string.Join(", ", WinappStore.FindForTest(WinappList.Read("[App *]\nDetectFile=%AppData%\\App\n" + rule), "test.ini", pc, new CleanupItem[0], CancellationToken.None).Items
                .Select(item => item.Rule.Files(new HashSet<string>(StringComparer.OrdinalIgnoreCase), CancellationToken.None))
                .SelectMany(files => Enumerable.Range(0, files.Count).Select(i => files[i].Path.Substring(root.Length))).OrderBy(path => path, StringComparer.Ordinal));
            const string Spare = "ExcludeKey1=FILE|%AppData%\\App\\logs\\|keep.log\nExcludeKey2=PATH|%AppData%\\App\\saves\\|*.*\n", Left = @"\Elsewhere\App\logs\a.log";
            string link = Found("FileKey1=%AppData%\\App|*.*|RECURSE\n" + Spare), wild = Found("FileKey1=%AppData%\\App|*.*|RECURSE\nExcludeKey1=FILE|%AppData%\\*\\logs\\|keep.log\nExcludeKey2=PATH|%AppData%\\A*\\saves\\|*.*\n");
            check(link == Left && wild == Left, "what a rule spares is spared where a link leads to its folder too (" + link + "; " + wild + ")");
            string real = Found("FileKey1=%Elsewhere%\\App|*.*|RECURSE\n" + Spare);
            check(real == Left, "and where the rule itself names the folder without the link (" + real + ")");
            int found = pc.Of(Rule(@"FileKey1=%LocalAppData%|*.*|RECURSE"), out int kept).Count, named = pc.Of(Rule(@"FileKey1=%LocalAppData%\Microsoft|*.*|RECURSE"), out _).Count;
            check(found == 0 && kept == 1 && named == 1, "a folder that programs share is kept from a rule where it was moved to as well (" + found + ", " + named + ")");
        }

        static void Kept(Action<bool, string> check)
        {
            var never = new[]
            {
                @"HKCU\Software", @"HKCU\Software\Microsoft", @"HKCU\Software\Classes", @"HKCU\Software\Classes\.txt", @"HKCU\Software\Policies\Something\Here", @"HKLM\Software\Microsoft\Windows\CurrentVersion\Run",
                @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer", @"HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\App",
                @"HKLM\System\CurrentControlSet\Services\App", @"HKLM\SAM\SAM", @"HKCU\Environment", @"HKCU\Software\Microsoft\Windows NT\CurrentVersion\Winlogon", @"HKU\S-1-5-21-1-2-3-1001\Software\App\Recent",
                @"HKLM\Software\Microsoft\Windows Defender\Exclusions", @"HKCU\Software\App",
            };
            var let = new[]
            {
                @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\RecentDocs", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU",
                @"HKCU\Software\Microsoft\Windows\CurrentVersion\Applets\Paint\Recent File List", @"HKCU\Software\App\Recent File List",
            };
            var wrong = never.Where(key => !WinappRegistry.Keeps(WinappRegistry.Plain(key), true)).Concat(let.Where(key => WinappRegistry.Keeps(WinappRegistry.Plain(key), true))).ToList();
            check(wrong.Count == 0, "keys that Windows, the start of programs and file types need are kept, lists of recent files are not" + (wrong.Count > 0 ? ": " + string.Join(", ", wrong) : ""));
            check(WinappRegistry.Plain("HKCR\\.txt") == null && WinappRegistry.Plain("nothing") == null && WinappRegistry.Plain(@"HKCU\\Software") == null, "a key of another hive, or a broken one, is none");
        }

        static void Entries(string folder, Action<bool, string> check)
        {
            const string top = @"Software\SpaceTide Checks";
            string mine = top + "\\" + Guid.NewGuid().ToString("N"), full = @"HKEY_CURRENT_USER\" + mine;
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(mine + @"\Recent\Deep [1]"))
                {
                    key.SetValue("", "default \"quoted\" C:\\path");
                    key.SetValue("line", "one\r\ntwo");
                    key.SetValue("number", -2, RegistryValueKind.DWord);
                    key.SetValue("long", 1L << 40, RegistryValueKind.QWord);
                    key.SetValue("many", new[] { "a", "", "\u00e4\u4e2d" }, RegistryValueKind.MultiString);
                    key.SetValue("place", "%TEMP%\\x", RegistryValueKind.ExpandString);
                    key.SetValue("bytes", Enumerable.Range(0, 300).Select(i => (byte)i).ToArray(), RegistryValueKind.Binary);
                    key.SetValue("a \\ \"name\"", "\u00fc \u4e2d\u6587");
                }
                using (var key = Registry.CurrentUser.CreateSubKey(mine + @"\Settings")) { key.SetValue("Last file", "x"); key.SetValue("Theme", "dark"); }
                string before = Said(mine);
                var rule = Rule("RegKey1=HKCU\\" + mine + "\\Recent\nRegKey2=HKCU\\" + mine + "\\Settings|Last file\nRegKey3=HKCU\\" + mine + "\\Missing\nRegKey4=HKCU\\Environment|Path\nRegKey5=HKCU\\" + mine + "\\Settings|Theme\n" +
                    "ExcludeKey1=REG|HKCU\\" + mine + "\\Other");
                var entries = WinappRegistry.Of(rule, out int kept);
                check(entries.Count == 3 && kept == 1 && entries[0].Count == 10 && entries[1].Count == 1 && !entries[0].Machine, "the entries of a rule that are there are counted, and what Windows needs is refused (" +
                    string.Join(", ", entries.Select(entry => entry.Count)) + "; " + kept + ")");
                if (entries.Count != 3) return;
                entries.RemoveAt(2);
                string file = Path.Combine(folder, "backup.reg");
                var gone = new HashSet<WinappRegistry.Entry>();
                check(WinappRegistry.Backup(entries, file, gone) && gone.Count == 0 && Said(mine) == before, "a backup is written and changes nothing");
                check(!WinappRegistry.Backup(entries, file, gone), "a backup never replaces another one");
                int went = entries.Sum(entry => WinappRegistry.Remove(entry, out bool failed) + (failed ? 1000 : 0));
                using (var recent = Registry.CurrentUser.OpenSubKey(mine + @"\Recent"))
                using (var settings = Registry.CurrentUser.OpenSubKey(mine + @"\Settings"))
                    check(went == 11 && recent == null && settings?.GetValue("Last file") == null && (string)settings?.GetValue("Theme") == "dark", "exactly the entries of the rule are removed (" + went + ")");
                using (var import = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"), "import \"" + file + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true }))
                {
                    import.StandardError.ReadToEnd();
                    import.WaitForExit(20000);
                }
                string after = Said(mine);
                check(after == before, "Windows puts all of them back from the backup, bit for bit" + (after == before ? "" : "\n" + before + "\n" + after));
                check(!WinappRegistry.Keeps(full + @"\Recent", true) && WinappRegistry.Remove(new WinappRegistry.Entry { Key = @"HKEY_CURRENT_USER\Environment" }, out bool refused) == 0 && refused,
                    "what is kept is refused again when it would be removed");
            }
            finally
            {
                Registry.CurrentUser.DeleteSubKeyTree(mine, throwOnMissingSubKey: false);
                using var left = Registry.CurrentUser.OpenSubKey(top);
                if (left != null && left.SubKeyCount + left.ValueCount == 0) Registry.CurrentUser.DeleteSubKey(top, throwOnMissingSubKey: false);
            }
        }

        /// <summary>A key whose name has a zero in it, as a few programs make them so that nobody can open it.  It is one that
        /// Windows forgets by itself when the person signs out.</summary>
        static unsafe void Unopened(string folder, Action<bool, string> check)
        {
            const string top = @"Software\SpaceTide Checks";
            string mine = top + "\\" + Guid.NewGuid().ToString("N");
            IntPtr odd = IntPtr.Zero;
            try
            {
                using (var parent = Registry.CurrentUser.CreateSubKey(mine + @"\Recent")) parent.SetValue("Last file", "x");
                using (var parent = Registry.CurrentUser.CreateSubKey(mine + @"\Plain")) parent.SetValue("Last file", "x");
                using (var parent = Registry.CurrentUser.OpenSubKey(mine + @"\Recent", writable: true))
                    fixed (char* name = "odd\0key")
                    {
                        var text = new Native.UNICODE_STRING { Length = 14, MaximumLength = 14, Buffer = (IntPtr)name };
                        var about = new Native.OBJECT_ATTRIBUTES { Length = sizeof(Native.OBJECT_ATTRIBUTES), RootDirectory = parent.Handle.DangerousGetHandle(), ObjectName = (IntPtr)(&text), Attributes = Native.OBJ_CASE_INSENSITIVE };
                        const int All = 0xF003F, Volatile = 1;
                        int status = NtCreateKey(out odd, All, ref about, 0, IntPtr.Zero, Volatile, IntPtr.Zero);
                        check(status == 0, "a key with a zero in its name is there for the check (" + status.ToString("x") + ")");
                        if (status != 0) return;
                    }
                var rule = Rule("RegKey1=HKCU\\" + mine + "\\Recent\nRegKey2=HKCU\\" + mine + "\\Plain");
                var entries = WinappRegistry.Of(rule, out _);
                check(entries.Count == 1 && entries[0].Key.EndsWith("Plain", StringComparison.Ordinal), "a key that holds one nobody can open is left out, and the rest of the rule is not (" + entries.Count + ")");
                var held = new WinappRegistry.Entry { Key = @"HKEY_CURRENT_USER\" + mine + @"\Recent" };
                bool saved = WinappRegistry.Backup(new[] { held }, Path.Combine(folder, "odd.reg"), new HashSet<WinappRegistry.Entry>());
                int went = WinappRegistry.Remove(held, out bool failed);
                using var left = Registry.CurrentUser.OpenSubKey(mine + @"\Recent");
                check(!saved && went == 0 && failed && (string)left?.GetValue("Last file") == "x", "it cannot be saved in a backup, and it is not removed");
            }
            finally
            {
                if (odd != IntPtr.Zero) { NtDeleteKey(odd); Native.NtClose(odd); }
                Registry.CurrentUser.DeleteSubKeyTree(mine, throwOnMissingSubKey: false);
                using var left = Registry.CurrentUser.OpenSubKey(top);
                if (left != null && left.SubKeyCount + left.ValueCount == 0) Registry.CurrentUser.DeleteSubKey(top, throwOnMissingSubKey: false);
            }
        }

        [System.Runtime.InteropServices.DllImport("ntdll.dll", ExactSpelling = true)]
        static extern int NtCreateKey(out IntPtr key, int access, ref Native.OBJECT_ATTRIBUTES about, int title, IntPtr kind, int options, IntPtr disposition);
        [System.Runtime.InteropServices.DllImport("ntdll.dll", ExactSpelling = true)]
        static extern int NtDeleteKey(IntPtr key);

        static string Said(string path)
        {
            var text = new StringBuilder();
            void Add(string at)
            {
                using var key = Registry.CurrentUser.OpenSubKey(at);
                if (key == null) return;
                text.Append('[').Append(at).Append(']');
                foreach (string name in key.GetValueNames().OrderBy(name => name, StringComparer.Ordinal))
                {
                    object value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    text.Append(name).Append('=').Append(key.GetValueKind(name)).Append(':')
                        .Append(value is byte[] bytes ? BitConverter.ToString(bytes) : value is string[] many ? string.Join("|", many) : value).Append(';');
                }
                foreach (string name in key.GetSubKeyNames().OrderBy(name => name, StringComparer.Ordinal)) Add(at + "\\" + name);
            }
            Add(path);
            return text.ToString();
        }
    }
}
