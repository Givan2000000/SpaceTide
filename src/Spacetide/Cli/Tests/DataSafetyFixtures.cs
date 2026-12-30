using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    /// <summary>
    /// What keeps SpaceTide from losing files or its own data: nothing of its own is written on a drive whose deleted
    /// files are being looked for, two copies running at once keep each other's settings, the Recycle Bin is never
    /// handed a name Windows would read as another file's, a drive mounted in a folder is never read as the drive it is
    /// mounted on, and the background follower keeps its record through a listing that missed a saved scan.
    /// </summary>
    static class DataSafetyFixtures
    {
        public static void Run(StringBuilder sb, string dir, Action<bool, string> check)
        {
            sb.AppendLine("-- data safety --");
            Directory.CreateDirectory(dir);
            RecycleNames(dir, check);
            LetterRoots(check);
            SameDriveOtherName(sb, check);
            EveryProfileKept(check);
            SettingsOfTwoCopies(check);
            FollowerRecords(check);
            FollowerStartup(dir, check);
            ExploreMenuOfAnotherCopy(dir, check);
            WritesHeldWhileRecovering(dir, check);
        }

        static void RecycleNames(string dir, Action<bool, string> check)
        {
            check(ShellRecycle.NormalizesAway(@"C:\Notes\letter.") && ShellRecycle.NormalizesAway(@"C:\Notes\letter ") &&
                  ShellRecycle.NormalizesAway(@"\\?\C:\Old \letter.txt") && ShellRecycle.NormalizesAway(@"\\server\share\x.\y.txt"),
                  "a name ending in a dot or a space, anywhere in the path, is one the shell would read as another");
            check(!ShellRecycle.NormalizesAway(@"C:\Notes\letter.txt") && !ShellRecycle.NormalizesAway(@"C:\Notes\.git\config") &&
                  !ShellRecycle.NormalizesAway(@"C:\") && !ShellRecycle.NormalizesAway(@"\\?\C:\Notes\a b.txt"),
                  "ordinary names, dot-folders and the root of a drive are handed to the shell as they are");

            // "notes." beside "notes": recycling the first must never take the second
            string folder = Path.Combine(dir, "recycle-names");
            Directory.CreateDirectory(folder);
            string plain = Path.Combine(folder, "notes"), dotted = @"\\?\" + plain + ".";
            File.WriteAllText(plain, "keep me");
            File.WriteAllText(dotted, "the one asked for");
            string error = ShellRecycle.Run(new[] { dotted }, IntPtr.Zero, null);
            check(error != null && error.Contains("ends in a dot or a space") && File.Exists(plain) && File.ReadAllText(plain) == "keep me" && File.Exists(dotted),
                  "a name ending in a dot is not sent to the Recycle Bin, and the file it would be read as stays where it is");
            try { File.Delete(dotted); } catch { }

            // Windows keeps no path this long in the bin: asked to recycle it, it would delete it for good
            string far = @"\\?\" + Path.Combine(folder, new string('a', 120), new string('b', 120));
            Directory.CreateDirectory(far);
            string deep = far + @"\deep.txt", why = null;
            File.WriteAllText(deep, "keep me");
            bool gone = false;
            error = ShellRecycle.Run(new[] { deep.Substring(4) }, IntPtr.Zero, (path, recycled) => gone = true, failed: (path, reason) => why = reason);
            check(why == ShellRecycle.TooLong && error == null && !gone && File.Exists(deep) && File.ReadAllText(deep) == "keep me",
                  $"what Windows cannot put into the Recycle Bin is not deleted instead: it stays, and that is said ({why ?? error ?? "nothing was said"})");
            // a folder with a name in it that the shell cannot follow: the reason is said in words, and nothing in it goes
            string odd = Path.Combine(folder, "odd");
            Directory.CreateDirectory(odd);
            string inside = @"\\?\" + odd + @"\notes.";
            File.WriteAllText(inside, "keep me");
            Directory.Move(@"\\?\" + Path.Combine(folder, new string('a', 120)), @"\\?\" + Path.Combine(odd, new string('a', 120)));
            why = null;
            error = ShellRecycle.Run(new[] { odd }, IntPtr.Zero, (path, recycled) => gone = true, failed: (path, reason) => why = reason);
            check(why == ShellRecycle.OddInside && error == null && !gone && File.Exists(inside) && File.Exists(@"\\?\" + Path.Combine(odd, new string('a', 120), new string('b', 120), "deep.txt")),
                  $"a folder the shell cannot follow to the end stays whole, and the reason is said in words ({why ?? error ?? "nothing was said"})");

            // one such item among others would take them all with it
            string first = Path.Combine(folder, "first.txt"), last = Path.Combine(folder, "last.txt"), longest = @"\\?\" + Path.Combine(odd, new string('a', 120), new string('b', 120), "deep.txt");
            foreach (string path in new[] { first, last }) File.WriteAllText(path, path);
            string usual = Recycled(first);   // ("stays" where the drive has no bin)
            string mixed = Recycled(first, longest.Substring(4), odd, last);
            check(usual != "gone" && mixed == $"{usual} stays stays {usual}" && File.ReadAllText(first) == first && File.ReadAllText(last) == last && File.Exists(longest) && File.Exists(inside),
                  $"items the Recycle Bin cannot take leave the others of the same batch their place in it ({mixed})");
            Directory.Delete(@"\\?\" + odd, true);
        }

        /// <summary>Recycles the items together and says of each: "bin" (it is put back), "stays" (and that was told) or "gone".</summary>
        static string Recycled(params string[] paths)
        {
            var told = new Dictionary<string, string>();
            string error = ShellRecycle.Run(paths, IntPtr.Zero, (path, recycled) => told[path] = recycled ? "bin" : "gone",
                failed: (path, reason) => told[path] = ShellRecycle.OnlyForGood(reason) ? "stays" : reason);
            foreach (var item in Core.Recover.RecycleBinList.ForDrive(Path.GetPathRoot(paths[0])).Items)
                if (item.Present && told.TryGetValue(item.Original, out string how) && how == "bin" && !Core.Recover.RecycleBinList.PutBack(item, out string why)) told[item.Original] = why;
            return error ?? string.Join(" ", paths.Select(path => !File.Exists(@"\\?\" + path) && !Directory.Exists(@"\\?\" + path) ? "gone" : told.TryGetValue(path, out string how) ? how : "nothing said"));
        }

        static void LetterRoots(Action<bool, string> check)
        {
            check(VolumeInfo.IsLetterRoot(@"C:\") && VolumeInfo.IsLetterRoot("d:") && VolumeInfo.IsLetterRoot(@"Z:\"),
                  "the root of a drive with a letter is opened by that letter");
            check(!VolumeInfo.IsLetterRoot(@"C:\Mount\Data\") && !VolumeInfo.IsLetterRoot(@"\\server\share\") && !VolumeInfo.IsLetterRoot("") &&
                  !VolumeInfo.IsLetterRoot(null) && !VolumeInfo.IsLetterRoot(@"1:\"),
                  "a drive mounted in a folder, a share or nothing has no letter of its own");
            var mounted = VolumeInfo.Query(@"C:\Mount\Data\");
            check(mounted.Letter == '\0' && !ScanEngine.CanUseMftIfElevated(mounted) && !UsnJournal.Query(@"C:\Mount\Data\").IsValid &&
                  Core.Recover.DeleteJournal.Read(@"C:\Mount\Data\", out string why) == null && why == "not a drive with a letter",
                  "a drive mounted in a folder is never scanned, followed or searched through the drive it is mounted on");
        }

        static void SameDriveOtherName(StringBuilder sb, Action<bool, string> check)
        {
            string windows = Safety.WindowsDir, drive = Path.GetPathRoot(windows);
            check(!VolumeInfo.IsShareOf(windows, drive) && !VolumeInfo.IsShareOf(Path.Combine(windows, "no such folder"), drive),
                  "a folder on a local drive is told from the drive it is on by its path, not its serial number (a cloned drive has the same one)");
            string share = @"\\localhost\" + drive[0] + @"$\";
            bool reachable = false;
            try { reachable = Directory.Exists(share); } catch { }
            if (reachable)
                check(VolumeInfo.IsShareOf(Path.Combine(share, "Recovered"), drive),
                      "a network path back to this PC's own drive (" + share + ") is that drive: recovered files are not saved there");
            else sb.AppendLine("SKIP  recover: " + share + " cannot be opened here (administrative shares off, or no rights), so a network path back to the drive is not tried");
        }

        static void EveryProfileKept(Action<bool, string> check)
        {
            var profiles = Safety.Profiles();
            string mine = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\');
            check(profiles.Contains(mine, StringComparer.OrdinalIgnoreCase) &&
                  profiles.All(p => Safety.Protected.Contains(p) && Safety.Protected.Contains(Path.Combine(p, "Documents"))),
                  "every account's profile and its Documents are kept, not only those of the account SpaceTide runs as (" + profiles.Count + " profiles)");
        }

        static void SettingsOfTwoCopies(Action<bool, string> check)
        {
            List<KeyValuePair<string, string>> L(params string[] pairs) =>
                pairs.Select(p => new KeyValuePair<string, string>(p.Substring(0, p.IndexOf('=')), p.Substring(p.IndexOf('=') + 1))).ToList();
            Dictionary<string, string> D(params string[] pairs) =>
                L(pairs).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
            string Of(List<KeyValuePair<string, string>> list, string key) => list.Where(kv => kv.Key == key).Select(kv => kv.Value).FirstOrDefault();

            // both copies read Chart=Bars, Theme=Dark, Set.0=C:\; the tray copy then saved Theme=Light and a second location
            var baseline = L("Chart=Bars", "Theme=Dark", @"Set.0=C:\");
            var seen = D("Chart=Bars", "Theme=Dark", @"Set.0=C:\");
            var disk = D("Chart=Bars", "Theme=Light", @"Set.0=C:\", @"Set.1=D:\");
            // this copy changed only the chart
            var merged = UI.Settings.Merge(L("Chart=Treemap", "Theme=Dark", @"Set.0=C:\"), baseline, seen, disk);
            check(Of(merged, "Chart") == "Treemap" && Of(merged, "Theme") == "Light" && Of(merged, "Set.1") == @"D:\",
                  "two copies running at once: each saves what it changed and keeps what the other saved since");

            // the other copy took the second location out; this copy, which did not touch it, leaves it out
            var shorter = UI.Settings.Merge(L("Chart=Bars", "Theme=Dark", @"Set.0=C:\", @"Set.1=D:\"), L("Chart=Bars", "Theme=Dark", @"Set.0=C:\", @"Set.1=D:\"),
                D("Chart=Bars", "Theme=Dark", @"Set.0=C:\", @"Set.1=D:\"), D("Chart=Bars", "Theme=Dark", @"Set.0=C:\"));
            check(Of(shorter, "Set.1") == null && Of(shorter, "Set.0") == @"C:\", "a location the other copy removed is not put back");

            // this copy took a location out itself; the file still holds it as both saw it
            var removedHere = UI.Settings.Merge(L(@"Set.0=C:\"), L(@"Set.0=C:\", @"Set.1=D:\"), D(@"Set.0=C:\", @"Set.1=D:\"), D(@"Set.0=C:\", @"Set.1=D:\"));
            check(Of(removedHere, "Set.1") == null, "a location this copy removed stays removed");

            check(UI.Settings.Merge(L("Chart=Treemap"), baseline, seen, null).Count == 1, "with no file to merge with, the settings are saved as they are");
        }

        static void FollowerRecords(Action<bool, string> check)
        {
            var missing = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var followed = new[] { @"C:\", @"D:\" };
            var both = new HashSet<string>(followed, StringComparer.OrdinalIgnoreCase);
            var onlyC = new HashSet<string>(new[] { @"C:\" }, StringComparer.OrdinalIgnoreCase);
            var none = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            bool kept = JournalFollower.Forgotten(followed, onlyC, missing).Count == 0 && JournalFollower.Forgotten(followed, none, missing).Count == 0;
            check(kept, "a drive missing from one or two listings of the saved scans keeps its record (a scan being written, a folder busy)");
            var gone = JournalFollower.Forgotten(followed, none, missing);
            check(gone.Count == 1 && gone[0] == @"D:\", "the record goes once three listings in a row miss its drive");
            missing.Clear();
            JournalFollower.Forgotten(followed, none, missing);
            JournalFollower.Forgotten(followed, none, missing);
            JournalFollower.Forgotten(followed, both, missing);
            check(JournalFollower.Forgotten(followed, none, missing).Count == 0 && JournalFollower.Forgotten(followed, none, missing).Count == 0,
                  "a drive back in a listing starts the count again");
        }

        [System.Security.SuppressUnmanagedCodeSecurity]
        static class Hive
        {
            [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
            internal static extern int RegLoadAppKey(string file, out SafeRegistryHandle handle, int access, int options, int reserved);
        }

        // The private hive lives in the fixture folder. No user's startup keys, helpers or stop events are touched.
        internal static void FollowerStartup(string dir, Action<bool, string> check)
        {
            const string run = @"Software\Microsoft\Windows\CurrentVersion\Run", name = "SpacetideFollower";
            const string exe = @"C:\Current\SpaceTide.exe", ours = "\"" + exe + "\" --follow";
            const string other = "\"C:\\Previous copy\\SpaceTide.exe\" --follow";
            int result = Hive.RegLoadAppKey(Path.Combine(dir, "follower-" + Guid.NewGuid().ToString("N") + ".dat"),
                out var handle, (int)System.Security.AccessControl.RegistryRights.FullControl, 1, 0);
            if (result != 0) throw new System.ComponentModel.Win32Exception(result);
            using var user = RegistryKey.FromHandle(handle);
            int starts = 0, stops = 0;
            string Change(bool on) => JournalFollower.ChangeRegistration(user, exe, on, start => { if (start) starts++; else stops++; });
            bool Enabled() => JournalFollower.Registered(user, exe);

            check(!Enabled() && user.SubKeyCount == 0, "a saved follow preference cannot create a sign-in entry");
            check(Change(true) == null && Enabled() && starts == 1, "an explicit choice starts the follower");
            using var key = user.OpenSubKey(run, true);
            object Read() => key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            check(Read() as string == ours && Change(false) == null && stops == 1 && !Enabled() && Read() == null,
                "an explicit opt-out removes the follower and it stays off");
            key.SetValue(name, other);
            check(!Enabled() && Read() as string == other, "a second copy cannot take the follower on startup");
            bool failed = false;
            try { JournalFollower.ChangeRegistration(user, exe, true, _ => throw new IOException()); }
            catch (IOException) { failed = true; }
            check(failed && Read() as string == other, "a failed start restores the previous follower command");
            check(Change(true) == null && Enabled() && starts == 2, "only an explicit choice can move the follower to a new copy");
            key.SetValue(name, other);
            check(Change(false) == null && Read() == null && stops == 2, "an explicit opt-out can remove a previous copy's follower");
            key.SetValue(name, other.Replace("SpaceTide.exe", "SpaceTide-Free.exe"));
            check(!Enabled() && JournalFollower.ChangeRegistration(user, exe, true, _ => { }) == null && Enabled(), "an explicit choice can move it from a portable SpaceTide Free");
            foreach (object foreign in new object[] { 42, "", other + " --extra", "\"relative\\SpaceTide.exe\" --follow",
                "\"C:\\App:*\\SpaceTide.exe\" --follow", "\"\\\\Server\\SpaceTide.exe\" --follow",
                "\"C:\\Other.exe\" --follow", "\"C:\\A\\..\\SpaceTide.exe\" --follow", "\"C:\\Other.exe\" \"C:\\SpaceTide.exe\" --follow" })
            {
                key.SetValue(name, foreign);
                check(!Enabled() && Change(true) != null && Change(false) == null && Equals(Read(), foreign) && starts == 2 && stops == 2,
                    "unrecognized startup commands and types stay untouched");
            }
            key.SetValue(name, ours, RegistryValueKind.ExpandString);
            check(!Enabled() && Change(true) != null && Change(false) == null && Read() as string == ours &&
                key.GetValueKind(name) == RegistryValueKind.ExpandString, "an expandable command is never treated as our registration");
            key.SetValue(name, ours);
            using var approval = user.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            foreach (int state in new[] { 2, 6, 3, 7, 0 })
            {
                approval.SetValue(name, BitConverter.GetBytes(state));
                check(Enabled() == (state == 2 || state == 6), "the follower respects Windows startup state " + state);
            }
            foreach (object blocked in new object[] { new byte[] { 2 }, 2, BitConverter.GetBytes(3) })
            {
                approval.SetValue(name, blocked);
                check(!Enabled() && Change(true) != null && starts == 2 && Read() as string == ours,
                    "a disabled or malformed startup approval blocks the follower");
            }
            check(Change(false) == null && Read() == null && Change(true) != null && Read() == null &&
                ((byte[])approval.GetValue(name)).SequenceEqual(BitConverter.GetBytes(3)), "opting out preserves Windows' disabled startup flag");

            var volumes = new Dictionary<char, string> { ['D'] = "offline" };
            check(UI.Views.SettingsView.SelectScheduledDrive(volumes, 'D', "new", true) &&
                !UI.Views.SettingsView.SelectScheduledDrive(volumes, 'D', "offline", false) && volumes['D'] == "new" &&
                UI.Views.SettingsView.SelectScheduledDrive(volumes, 'D', "new", false) && volumes.Count == 0,
                "unchecking a missing drive never clears its replacement on the same letter");
        }

        // "SpaceTide…" in File Explorer's menu, left by another copy of SpaceTide that is still there (a preview in
        // another folder): this copy never takes it at its start, and the person's own choice in Settings turns it on
        // for this copy, or removes it. Another program's entry stays untouched. In a private hive, as above.
        static void ExploreMenuOfAnotherCopy(string dir, Action<bool, string> check)
        {
            const string classes = @"Software\Classes\", file = @"*\shell\Spacetide", folder = @"Directory\shell\Spacetide";
            string other = Path.Combine(dir, "another copy", "SpaceTide.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(other));
            File.WriteAllBytes(other, new byte[0]);
            string own = ShellIntegration.ExePath;
            int result = Hive.RegLoadAppKey(Path.Combine(dir, "menu-" + Guid.NewGuid().ToString("N") + ".dat"),
                out var handle, (int)System.Security.AccessControl.RegistryRights.FullControl, 1, 0);
            if (result != 0) throw new System.ComponentModel.Win32Exception(result);
            using var user = RegistryKey.FromHandle(handle);
            void Entry(string key, string exe, string command, string label = "SpaceTide…")
            {
                using var verb = user.CreateSubKey(classes + key);
                verb.SetValue("", label);
                verb.SetValue("Icon", "\"" + exe + "\",0");
                verb.SetValue("MultiSelectModel", "Single");
                verb.SetValue("NeverDefault", "");
                verb.SetValue("NoWorkingDirectory", "");
                using var cmd = verb.CreateSubKey("command");
                cmd.SetValue("", command);
            }
            string Command(string key)
            {
                using var cmd = user.OpenSubKey(classes + key + @"\command");
                return cmd?.GetValue("") as string;
            }
            string theirs = "\"" + other + "\" " + ShellIntegration.FileArg + " \"%1\"";

            Entry(file, other, theirs);
            check(ShellIntegration.InspectScans(user, classes) == ShellIntegration.MenuState.Partial,
                "another copy's menu entry alone shows as some commands missing");
            check(ShellIntegration.OtherScanCopy(user, classes) == other, "and says which copy it opens");
            ShellIntegration.WriteScans(user, classes, ShellIntegration.ScanChange.Repair);
            check(Command(file) == theirs && Command(folder) == null, "at its start a copy never takes the menu from another copy that is there");
            check(ShellIntegration.CanEnableScans(user, classes), "turned on in Settings, the menu may move from another copy to this one");
            ShellIntegration.WriteScans(user, classes, ShellIntegration.ScanChange.Enable);
            check(ShellIntegration.InspectScans(user, classes) == ShellIntegration.MenuState.On &&
                Command(file).StartsWith("\"" + own + "\" ", StringComparison.OrdinalIgnoreCase),
                "and then every entry opens this copy");
            check(ShellIntegration.OtherScanCopy(user, classes) == null, "and no other copy is named");
            ShellIntegration.WriteScans(user, classes, ShellIntegration.ScanChange.Disable);
            check(ShellIntegration.InspectScans(user, classes) == ShellIntegration.MenuState.Off && user.OpenSubKey(classes + @"*") == null &&
                user.OpenSubKey(classes + "Directory") == null, "turned off, every entry goes, with the keys it alone kept");
            Entry(file, other, theirs);
            ShellIntegration.WriteScans(user, classes, ShellIntegration.ScanChange.Disable);
            check(Command(file) == null && ShellIntegration.InspectScans(user, classes) == ShellIntegration.MenuState.Off,
                "turned off, another copy's entry goes too");

            // the forms earlier versions wrote, from a copy that is gone
            string gone = Path.Combine(dir, "gone", "SpaceTide.exe");
            foreach (string args in new[] { " --scan \"%1\"", " \"%V\"", " --scan \"%V\\.\"" })
            {
                Entry(folder, gone, "\"" + gone + "\"" + args, "Scan with SpaceTide");
                check(ShellIntegration.OtherScanCopy(user, classes) == gone && ShellIntegration.CanEnableScans(user, classes), "a command left by a copy that is gone is known as its own:" + args);
                ShellIntegration.WriteScans(user, classes, ShellIntegration.ScanChange.Enable);
                check(ShellIntegration.InspectScans(user, classes) == ShellIntegration.MenuState.On && Command(folder).Contains(own), "and one click gives it to this copy");
                ShellIntegration.WriteScans(user, classes, ShellIntegration.ScanChange.Disable);
            }
            Entry(folder, gone, "\"" + gone + "\" --delete \"%1\"");
            check(ShellIntegration.OtherScanCopy(user, classes) == null && !ShellIntegration.CanEnableScans(user, classes), "a command SpaceTide never wrote is not taken for one of its own");
            user.DeleteSubKeyTree(classes + folder);

            string foreign = "\"C:\\Tools\\Menu.exe\" \"%1\"";
            Entry(folder, @"C:\Tools\Menu.exe", foreign);
            check(!ShellIntegration.CanEnableScans(user, classes), "another program's entry blocks turning the menu on");
            ShellIntegration.WriteScans(user, classes, ShellIntegration.ScanChange.Disable);
            check(Command(folder) == foreign, "and turning it off leaves that entry as it is");
        }

        static void WritesHeldWhileRecovering(string dir, Action<bool, string> check)
        {
            string data = Path.Combine(dir, "data"), scanned = Path.Combine(dir, "scanned");
            Directory.CreateDirectory(data);
            Directory.CreateDirectory(scanned);
            File.WriteAllText(Path.Combine(scanned, "a.txt"), "some text");
            string oldData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            var settings = UI.Settings.Current;
            bool wasSimple = settings.Simple;
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", data);
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(data));
                check(!AppData.WritesHeld, "SpaceTide saves its own data normally while no drive is searched for deleted files");
                var tree = ScanEngine.Scan(new ScanOptions { Path = scanned, Method = ScanMethod.Enumerate, Threads = 1 }, new ScanProgress(), CancellationToken.None);
                string settingsFile = Path.Combine(data, "settings.ini");
                bool ended = false;
                Action onEnded = () => ended = true;
                AppData.HoldEnded += onEnded;
                try
                {
                    using (AppData.HoldWrites(new[] { root }))
                    {
                        check(AppData.WritesHeld && AppData.IsOnDrive(root), "while the data folder's drive is searched for deleted files, writes there are held");
                        ScanCache.Save(tree);
                        string snapshot = Snapshots.Save(tree);
                        using (new ScanHistory("Scan", scanned)) { }
                        settings.Simple = !wasSimple;
                        settings.Save();
                        check(ScanCache.Find(scanned) == null && snapshot == null && Snapshots.List(scanned).Count == 0 && !File.Exists(settingsFile) &&
                              !Directory.Exists(Path.Combine(data, "ScanHistory")),
                              "nothing of SpaceTide's own (saved scan, snapshot, run history, settings) is written on a drive being searched");
                    }
                    check(ended && !AppData.WritesHeld, "the hold ends when Recover lets go of the drive");
                    settings.WaitForSave();
                    check(File.Exists(settingsFile) && UI.Settings.Read(settingsFile).Simple == !wasSimple,
                          "settings changed while the drive was held are saved as soon as the hold ends");
                    ScanCache.Save(tree);
                    check(ScanCache.Find(scanned) != null, "once the hold ends, the scan is saved again as usual");

                    // another SpaceTide writes its settings just then: a click here goes on, and what it changed follows
                    string before = File.ReadAllText(settingsFile);
                    bool meanwhile = false;
                    UI.Settings.WriteLocked(() =>
                    {
                        settings.Simple = wasSimple;
                        settings.Save();
                        settings.Simple = !wasSimple;
                        settings.Save();
                        settings.Simple = wasSimple;
                        settings.Save();
                        meanwhile = File.ReadAllText(settingsFile) == before;
                    });
                    settings.WaitForSave();
                    check(meanwhile && File.ReadAllText(settingsFile) != before && UI.Settings.Read(settingsFile).Simple == wasSimple &&
                          Directory.GetFiles(data, "*.tmp").Length == 0,
                          "a change is saved beside the window: nothing waits for the file, and the last state is the one that is kept");
                    settings.Simple = !wasSimple;
                    check(settings.TrySave() && UI.Settings.Read(settingsFile).Simple == !wasSimple, "a save that has to be known about is made at once" + Took());

                    string Took()
                    {
                        double Longest(Action save) => Enumerable.Range(0, 20).Max(i =>
                        {
                            var watch = System.Diagnostics.Stopwatch.StartNew();
                            save();
                            return watch.Elapsed.TotalMilliseconds;
                        });
                        double beside = Longest(settings.Save), atOnce = Longest(() => settings.TrySave());
                        return $" (longest of twenty: {atOnce:0.0} ms, beside the window {beside:0.00} ms)";
                    }
                }
                finally { AppData.HoldEnded -= onEnded; }

                // another SpaceTide's hold, seen through its named event alone
                string name = AppData.EventName(root.TrimEnd('\\').ToUpperInvariant() + "\\");
                using (new EventWaitHandle(false, EventResetMode.ManualReset, name))
                    check(AppData.WritesHeld && AppData.IsHeld(Path.Combine(data, "anything")), "a hold by another SpaceTide on this drive is seen here too");
                check(!AppData.WritesHeld, "and is gone when that SpaceTide lets go");
            }
            finally
            {
                settings.Simple = wasSimple;
                settings.ForgetFile();
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", oldData);
            }
        }
    }
}
