#if TESTS
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Spacetide.Core;

namespace Spacetide.UI
{
    internal partial class TransferWindow
    {
        // Time the first usable destination prompt in a fresh process, before any test setup or file work.
        static void MeasureStartup(string output, bool move)
        {
            var window = new TransferWindow(@"C:\Photos\Lisbon 2026", move)
            {
                ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -32000, Top = 0
            };
            window.ContentRendered += (s, e) =>
            {
                var now = DateTime.UtcNow;
                using var process = Process.GetCurrentProcess();
                var elapsed = now - process.StartTime.ToUniversalTime();
                if (Application.Current.Windows.Count != 1 || !window.Destination.IsVisible ||
                    window.Go.IsEnabled || window.Verify.IsChecked != move || window.Verify.IsEnabled == move)
                    throw new InvalidOperationException("Expected just the ready transfer prompt.");
                Directory.CreateDirectory(output);
                File.WriteAllLines(Path.Combine(output, "transfer-start.txt"), new[]
                {
                    $"ReadyMs={elapsed.TotalMilliseconds:F1}",
                    $"PrivateBytes={process.PrivateMemorySize64}",
                    $"WorkingSet={process.WorkingSet64}"
                });
                Application.Current.Shutdown(0);
            };
            window.Show();
        }

        static unsafe string[] ReadDrop(byte[] bytes)
        {
            fixed (byte* block = bytes)
                return TransferSources(FileDrop.Decode((IntPtr)block, (ulong)bytes.Length));
        }

        // Keep managed test selections intact. Serializing to DROPFILES would turn an
        // empty middle entry into an end marker before the app could validate it.
        static TransferWindow FromClipboard(DataObject data, string destination, Action preparePrompt = null) =>
            FromClipboard(data, data.GetData(DataFormats.FileDrop, false) as string[], destination, preparePrompt);

        static DataObject Files(string[] paths, params byte[] effect)
        {
            var data = new DataObject();
            data.SetData(DataFormats.FileDrop, paths);
            if (effect.Length > 0) data.SetData(DropEffect, new MemoryStream(effect));
            return data;
        }

        // Run as --bench-copy's external tool to time process startup through completion.
        // Only copy the harness's generated tree. Never move files or access the system clipboard.
        static void MeasurePaste(string output, bool verify, string timings, bool individual, Action preparePrompt)
        {
            var folder = new DirectoryInfo(output);
            if (folder.Name != "also" || folder.Parent?.Name != "to" || folder.Parent.Parent == null ||
                !folder.Exists || folder.EnumerateFileSystemInfos().Any())
                throw new ArgumentException("Expected an empty copy benchmark target.");
            string source = Path.Combine(folder.Parent.Parent.FullName, "from");
            // --individual selects top-level files. The parent checks the entire generated tree after timing.
            var window = FromClipboard(Files(individual ? Directory.GetFiles(source) : new[] { source }, 1, 0, 0, 0), output, preparePrompt);
            if (window == null) { Application.Current.Shutdown(1); return; }
            if (verify) window.Verify.IsChecked = true;
            window.ShowActivated = window.ShowInTaskbar = false;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -32000;
            window.ContentRendered += async (s, e) =>
            {
                var ready = DateTime.UtcNow;
                var watch = Stopwatch.StartNew();
                await window.Transfer();
                watch.Stop();
                if (timings != null)
                {
                    using var process = Process.GetCurrentProcess();
                    var start = process.StartTime.ToUniversalTime();
                    File.AppendAllText(timings, $"{verify} {watch.Elapsed.TotalMilliseconds:F1} ms after confirmation, " +
                        $"ready {(ready - start).TotalMilliseconds:F1} ms\n");
                }
                Application.Current.Shutdown(window._finished && window.Headline.Text == Words.Get(verify ? "Verified" : "Copy complete") ? 0 : 1);
            };
            window.Show();
        }

        // A developer-only isolated window. No Explorer settings are changed.
        internal static void Test(string[] args, Action preparePrompt)
        {
            int index = Array.IndexOf(args, "--transfer-test");
            if (index < 0 || index + 1 >= args.Length) { Application.Current.Shutdown(1); return; }
            string output = Path.GetFullPath(args[index + 1]);
            if (args.Contains("--bench-paste"))
            {
                int times = Array.IndexOf(args, "--paste-times");
                MeasurePaste(output, args.Contains("--verify"), times >= 0 ? args[times + 1] : null, args.Contains("--individual"), preparePrompt);
                return;
            }
            preparePrompt();
            if (args.Contains("--startup-only"))
            {
                MeasureStartup(output, args.Contains("--move"));
                return;
            }
            TestPrompt(output);
        }

        static string Tree(RegistryKey key)
        {
            var text = new System.Text.StringBuilder();
            void Walk(RegistryKey at, string path)
            {
                foreach (string value in at.GetValueNames().OrderBy(v => v, StringComparer.OrdinalIgnoreCase))
                    text.Append(path).Append(" :").Append(value).Append('=').Append(at.GetValue(value)).Append('\n');
                foreach (string name in at.GetSubKeyNames().OrderBy(v => v, StringComparer.OrdinalIgnoreCase))
                {
                    text.Append(path).Append('\\').Append(name).Append('\n');
                    using var sub = at.OpenSubKey(name);
                    if (sub != null) Walk(sub, path + "\\" + name);
                }
            }
            Walk(key, "");
            return text.ToString();
        }

        static void CheckTrayCommands(RegistryKey test, Action<bool, string> check)
        {
            const string name = "SpaceTide", other = "\"C:\\Other copy\\SpaceTide.exe\" --tray";
            object Read() => test.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            test.SetValue(name, other);
            BackgroundTasks.WriteTrayStart(test, true);
            check(Read() as string == other, "A portable launch with shared startup enabled preserves another copy's command");
            BackgroundTasks.WriteTrayStart(test, false);
            check(Read() as string == other, "A portable launch with startup off preserves another copy's command");
            BackgroundTasks.WriteTrayStart(test, true, startupChanged: true);
            check(Read() as string == BackgroundTasks.StartCommand, "Choosing sign-in explicitly starts this copy");
            BackgroundTasks.WriteTrayStart(test, false);
            check(Read() == null, "Turning off tray startup removes this copy's command");
            BackgroundTasks.WriteTrayStart(test, true);
            check(Read() as string == BackgroundTasks.StartCommand, "Shared startup restores a missing command");
            test.SetValue(name, other);
            BackgroundTasks.WriteTrayStart(test, false, startupChanged: true);
            check(Read() == null, "An explicit opt-out also stops a different SpaceTide copy at sign-in");
            foreach (var foreign in new[] { other + " --extra", "\"C:\\Other.exe\" --tray", "\"relative\\SpaceTide.exe\" --tray" })
            {
                test.SetValue(name, foreign);
                BackgroundTasks.WriteTrayStart(test, true, startupChanged: true);
                BackgroundTasks.WriteTrayStart(test, false, startupChanged: true);
                check(Read() as string == foreign, "An unrelated startup command is left alone");
            }
            test.SetValue(name, 37);
            BackgroundTasks.WriteTrayStart(test, true);
            BackgroundTasks.WriteTrayStart(test, false, startupChanged: true);
            check(Read() is int value && value == 37, "A non-command startup value is left alone");
            test.DeleteValue(name);
        }

        static void CheckPasteRecovery(RegistryKey test, string work, Action<bool, string> check)
        {
            const string name = "SpaceTidePaste";
            const string server = @"CLSID\{9D87C608-50E3-49D8-B7DD-B34E9F7B56E1}\InprocServer32";
            const string folder = @"Folder\shellex\DragDropHandlers\Zitah.SpaceTide";
            using var user = test.CreateSubKey("Recovery");
            using var classes = user.CreateSubKey(@"Software\Classes");
            using var run = user.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            using var refresh = new ShellIntegration.MenuRefresh(() => { });
            string gone = Directory.CreateDirectory(Path.Combine(work, "orphan")).FullName;
            string dll = Path.Combine(gone, "SpaceTide.Explorer.dll");
            string exe = Path.Combine(gone, "SpaceTide.exe");
            string command = ShellIntegration.QuoteArg(exe) + " " + ExplorerPaste.Switch + " " + ExplorerPaste.Direct;
            File.WriteAllText(dll, "Left on disk");
            void Orphan(string listener)
            {
                using var old = classes.CreateSubKey(server);
                old.SetValue("", dll);
                old.SetValue("Listener", listener);
                old.SetValue("ThreadingModel", "Apartment");
                run.SetValue(name, command, RegistryValueKind.ExpandString);
            }
            bool Choose(PasteMode mode) => ExplorerPaste.ChangeMode(run, mode,
                () => ExplorerPaste.RegisterShell(classes, ExplorerPaste.Enabled(mode), refresh));
            Orphan("different listener");
            string saved = Tree(classes);
            ExplorerPaste.RegisterShell(classes, false, refresh);
            check(!ExplorerPaste.EnsureShell(classes, refresh) && Tree(classes) == saved,
                "A DLL beside a missing program is insufficient evidence to change another listener");
            Orphan(ExplorerPaste.WindowTitle(exe, false));
            using (var foreign = classes.CreateSubKey(folder)) foreign.SetValue("", "another handler");
            saved = Tree(user);
            bool refused = false;
            try { Choose(PasteMode.Ask); }
            catch (IOException) { refused = true; }
            check(refused && Tree(user) == saved && run.GetValueKind(name) == RegistryValueKind.ExpandString,
                "A conflicting handler leaves the stale sign-in command and type unchanged");
            classes.DeleteSubKey(folder);
            check(Choose(PasteMode.System) && run.GetValue(name) == null && classes.OpenSubKey(server) == null && File.Exists(dll),
                "System paste removes a verified orphan registration even when the old DLL remains");
            Orphan(ExplorerPaste.WindowTitle(exe, false));
            // (the copy that is gone was one the user had chosen over a newer one: its mark goes with it)
            using (var marked = classes.CreateSubKey(server)) marked.SetValue("Chosen", "1");
            check(Choose(PasteMode.Ask) && ExplorerPaste.Inspect(run) == PasteMode.Ask && ExplorerPaste.ShellInstalled(classes),
                "Settings can reclaim a verified orphan registration");
            using (var marked = classes.OpenSubKey(server))
                check(marked.GetValue("Chosen") == null && marked.ValueCount == 3, "A reclaimed registration does not keep the other copy's mark");
            check(ExplorerPaste.CanWake(user), "A stopped listener can restart on Paste in Ask mode");
            classes.DeleteSubKey(folder);
            check(!ExplorerPaste.CanWake(user) && classes.OpenSubKey(folder) == null, "Paste cannot restore a missing registration");
            check(!ExplorerPaste.ShellInstalled(classes) && ExplorerPaste.EnsureShell(classes, refresh) &&
                ExplorerPaste.ShellInstalled(classes), "Release the shortcut only after the missing hook is restored");
            try
            {
                ExplorerPaste.ChangeMode(run, PasteMode.SpaceTide, () =>
                {
                    run.SetValue(name, "another copy");
                    throw new IOException();
                });
            }
            catch (IOException) { }
            check(run.GetValue(name) as string == "another copy", "A failed switch preserves a concurrent owner change");
            using var approval = user.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            check(!ExplorerPaste.CanWake(user), "Paste cannot launch for a different sign-in owner");
            run.DeleteValue(name);
            check(!ExplorerPaste.CanWake(user), "System paste leaves the listener stopped");
            check(ExplorerPaste.Write(run, PasteMode.SpaceTide) && ExplorerPaste.CanWake(user), "Always use SpaceTide can restart on Paste");
            check(ExplorerPaste.StartupAllowed(user), "A missing Windows startup preference allows sign-in");
            foreach (byte state in new byte[] { 2, 3, 6, 7 })
            {
                approval.SetValue(name, new byte[] { state, 0, 0, 0 });
                check(ExplorerPaste.CanWake(user) &&
                    ExplorerPaste.StartupAllowed(user) == (state == 2 || state == 6) && ((byte[])approval.GetValue(name))[0] == state,
                    "Respect Windows startup state " + state + " at sign-in, and restart on Paste in any");
            }
            approval.SetValue(name, new byte[] { 2 });
            check(!ExplorerPaste.StartupAllowed(user), "An incomplete Windows startup preference cannot enable sign-in");
        }

        static void CheckPasteUpgrade(RegistryKey test, string work, Action<bool, string> check)
        {
            const string name = "SpaceTidePaste";
            const string server = @"CLSID\{9D87C608-50E3-49D8-B7DD-B34E9F7B56E1}\InprocServer32";
            using var user = test.CreateSubKey("Package");
            using var classes = user.CreateSubKey(@"Software\Classes");
            using var run = user.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            using var approval = user.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            string exe = ShellIntegration.ExePath;
            string old = Path.Combine(Directory.CreateDirectory(work).FullName, "SpaceTide.exe");
            File.Copy(exe, old);
            var version = typeof(ExplorerPaste).Assembly.GetName().Version;
            var next = new Version(version.Major + 1, 0, 0, 0);
            int starts = 0;
            using var refresh = new ShellIntegration.MenuRefresh(() => { });
            bool Update(bool enable = false, Version target = null, Action launch = null, bool chosen = false) =>
                ExplorerPaste.UpdateRegistration(user, enable, target ?? next, refresh, launch ?? (() => starts++), chosen);
            string initial = Tree(user);
            check(Update() && starts == 0 && Tree(user) == initial, "Setup and portable launch leave System paste alone");
            check(Update(true) && starts == 1 && ExplorerPaste.Inspect(run) == PasteMode.Ask,
                "Only an explicit installer choice creates an Ask each time registration");
            ExplorerPaste.EnsureShell(classes, refresh);
            check(Update() && starts == 2 && ExplorerPaste.Inspect(run) == PasteMode.Ask, "Same-path update resumes the opted-in listener");
            check(ExplorerPaste.Write(run, PasteMode.System), "System paste removes the upgraded sign-in entry");
            string leftover = Tree(user);
            check(Update() && starts == 2 && Tree(user) == leftover, "A shell registration alone never re-enables Paste");
            ExplorerPaste.RegisterShell(classes, false, refresh);
            check(Update() && Tree(user) == initial, "After opting out, the next update keeps Paste off");

            using var owner = classes.CreateSubKey(server);
            string oldLibrary = Path.Combine(work, "SpaceTide.Explorer.dll");
            string oldTitle = ExplorerPaste.WindowTitle(old, false);
            owner.SetValue("ThreadingModel", "Apartment");
            foreach (string suffix in new[] { "", " " + ExplorerPaste.Direct })
            {
                string command = ShellIntegration.QuoteArg(old) + " " + ExplorerPaste.Switch + suffix;
                run.SetValue(name, command);
                owner.SetValue("", oldLibrary);
                owner.SetValue("Listener", oldTitle);
                int before = starts;
                string saved = Tree(user);
                check(Update(true) && starts == before && Tree(user) == saved, "Setup opt-in cannot replace an existing choice");
                check(!Update(target: version) && !Update(target: new Version(1, 0)) && Tree(user) == saved && starts == before,
                    "Same-version and older portable packages cannot take the listener back");
                // The user's own choice in the program is another matter: an equal or older copy takes Paste then,
                // under the same checks, and keeps Ask or Always as it was.
                check(ExplorerPaste.OtherCopy(user, out string holder, out var held) && holder == old && held != null,
                    "The copy that holds Paste is named with its version");
                approval.SetValue(name, new byte[] { 3, 0, 0, 0 });
                check(!Update(target: version, chosen: true) && starts == before && run.GetValue(name) as string == command &&
                    owner.GetValue("") as string == oldLibrary && owner.GetValue("Listener") as string == oldTitle,
                    "A chosen copy does not claim Paste while Windows has its sign-in start disabled");
                approval.DeleteValue(name);
                check(Tree(user) == saved, "A refused choice leaves the registration as it was");
                owner.SetValue("Listener", "unrelated");
                check(!Update(target: version, chosen: true) && owner.GetValue("Listener") as string == "unrelated" && starts == before,
                    "A different listener blocks a chosen switch as well");
                owner.SetValue("Listener", oldTitle);
                bool refused = false;
                try { Update(target: version, launch: () => throw new IOException(), chosen: true); }
                catch (IOException) { refused = true; }
                check(refused && Tree(user) == saved, "A chosen switch whose listener does not start restores the exact previous registration");
                foreach (var pretend in new[] { version, new Version(1, 0) })
                {
                    check(Update(target: pretend, chosen: true) && starts == before + 1 && owner.GetValue("") as string == ExplorerPaste.Library &&
                        owner.GetValue("Listener") as string == ExplorerPaste.Title &&
                        ExplorerPaste.Inspect(run) == (suffix.Length == 0 ? PasteMode.Ask : PasteMode.SpaceTide) &&
                        !ExplorerPaste.OtherCopy(user, out _, out _) && ExplorerPaste.KeepsChoice(user),
                        "A copy the user chose takes Paste from " + (pretend == version ? "an equal" : "a newer") + " copy and preserves " +
                        (suffix.Length == 0 ? "Ask" : "Always"));
                    // As the other copy sees it at its next start: the copy the user chose holds Paste, and it is newer.
                    run.SetValue(name, command);
                    owner.SetValue("", oldLibrary);
                    owner.SetValue("Listener", oldTitle);
                    before = starts;
                    string kept = Tree(user);
                    check(!Update() && Tree(user) == kept && starts == before, "A newer copy leaves Paste with the copy the user chose over it");
                    check(Update(chosen: true) && starts == before + 1 && owner.GetValue("") as string == ExplorerPaste.Library &&
                        !ExplorerPaste.KeepsChoice(user), "Choosing the newer copy takes Paste, and newer copies follow by themselves again");
                    run.SetValue(name, command);
                    owner.SetValue("", oldLibrary);
                    owner.SetValue("Listener", oldTitle);
                    before = starts;
                }
                saved = Tree(user);
                approval.SetValue(name, new byte[] { 3, 0, 0, 0 });
                check(Update() && run.GetValue(name) as string == command && starts == before, "Windows-disabled startup stays disabled");
                approval.DeleteValue(name);
                owner.SetValue("Listener", "unrelated");
                check(!Update() && owner.GetValue("Listener") as string == "unrelated" && starts == before, "A different listener blocks automatic migration");
                owner.SetValue("Listener", oldTitle);
                run.SetValue(name, command + " --extra");
                check(!Update() && starts == before, "Unrecognized arguments never count as consent");
                run.SetValue(name, command);
                bool failed = false;
                try { Update(launch: () => throw new IOException()); }
                catch (IOException) { failed = true; }
                check(failed && Tree(user) == saved, "A failed listener start restores the exact previous registration");
                check(Update() && starts == before + 1 && owner.GetValue("") as string == ExplorerPaste.Library &&
                    owner.GetValue("Listener") as string == ExplorerPaste.Title &&
                    ExplorerPaste.Inspect(run) == (suffix.Length == 0 ? PasteMode.Ask : PasteMode.SpaceTide),
                    "Newer package updates the paired shell and sign-in paths and preserves " + (suffix.Length == 0 ? "Ask" : "Always"));
            }
        }

        static void CheckScanCommands(RegistryKey test, string exe, Action<bool, string> check)
        {
            const string folder = @"Directory\shell\Spacetide", drive = @"Drive\shell\Spacetide";
            const string background = @"Directory\Background\shell\Spacetide";
            int notifications = 0;
            void Change(ShellIntegration.ScanChange change)
            {
                using var refresh = new ShellIntegration.MenuRefresh(() => notifications++);
                ShellIntegration.WriteScans(test, "", change, refresh);
            }
            ShellIntegration.MenuState State() => ShellIntegration.InspectScans(test, "");
            Change(ShellIntegration.ScanChange.Repair);
            check(State() == ShellIntegration.MenuState.Off, "Startup and transfer commands leave scanning off by default");

            Change(ShellIntegration.ScanChange.Enable);
            check(notifications == 1 && ShellIntegration.CanEnableScans(test, ""), "One refresh for all scan commands and none for idle startup");
            Change(ShellIntegration.ScanChange.Repair);
            check(notifications == 1, "Active scan commands need no startup refresh");
            foreach (var (key, pattern) in new[] { (folder, @"%1\."), (drive, @"%1\."), (background, @"%V\.") })
            {
                using var verb = test.OpenSubKey(key);
                using var command = verb?.OpenSubKey("command");
                check(verb?.GetValue("") as string == "SpaceTide…" &&
                    verb.GetValue("Icon") as string == $"\"{exe}\",0" && verb.GetValue("NeverDefault") != null &&
                    verb.GetValue("MultiSelectModel") as string == "Single" &&
                    command?.GetValue("") as string == $"\"{exe}\" --scan \"{pattern}\"", "Scan command for " + key);
            }
            using (var file = test.OpenSubKey(@"*\shell\Spacetide"))
            using (var command = file?.OpenSubKey("command"))
                check(file?.GetValue("") as string == "SpaceTide…" && file.GetValue("MultiSelectModel") as string == "Single" &&
                    command?.GetValue("") as string == $"\"{exe}\" --explorer-file \"%1\"", "Files open in Explore without a transfer");
            foreach (string target in new[] { @"D:\Photo albums\June & July Ω", @"D:\", @"\\server\share", @"\\server\share\Albums" })
            {
                string[] args = { "--scan", target + @"\." };
                check(!Cli.CommandLine.IsHeadless(args) && !ShellIntegration.TransferRequest(args, out _, out _) &&
                    MainWindow.ScanArgument(args) == target, "The main window receives the exact scan location " + target);
            }
            check(State() == ShellIntegration.MenuState.On, "All three Explorer scan locations are active");
            test.DeleteSubKeyTree(background);
            Change(ShellIntegration.ScanChange.Repair);
            check(State() == ShellIntegration.MenuState.Partial && test.OpenSubKey(background) == null,
                "Missing background command is detected and stays removed on startup");
            Change(ShellIntegration.ScanChange.Enable);
            using (var hidden = test.OpenSubKey(drive, writable: true)) hidden.SetValue("LegacyDisable", "");
            Change(ShellIntegration.ScanChange.Repair);
            check(State() == ShellIntegration.MenuState.Partial, "A hidden drive command stays hidden on startup");
            Change(ShellIntegration.ScanChange.Enable);
            check(State() == ShellIntegration.MenuState.On, "Explicit opt-in restores missing and disabled scan commands");
            using (var old = test.OpenSubKey(folder, writable: true))
            {
                old.SetValue("", "Analyze with SpaceTide");
                old.DeleteValue("MultiSelectModel");
                using var command = old.OpenSubKey("command", writable: true);
                command.SetValue("", $"\"{exe}\" \"%V\"");
            }
            Change(ShellIntegration.ScanChange.Repair);
            check(State() == ShellIntegration.MenuState.On, "Upgrade the previous Analyze command in place");
            test.DeleteSubKeyTree(background + @"\command");
            Change(ShellIntegration.ScanChange.Repair);
            check(State() == ShellIntegration.MenuState.Partial, "Startup leaves a removed scan target alone");
            Change(ShellIntegration.ScanChange.Enable);
            check(State() == ShellIntegration.MenuState.On, "Explicit opt-in repairs a missing scan target");
            ExplorerPaste.Write(test, PasteMode.System);
            check(State() == ShellIntegration.MenuState.On, "Removing transfers keeps all scan commands");
            ExplorerPaste.Write(test, PasteMode.Ask);
            int beforeDisable = notifications;
            Change(ShellIntegration.ScanChange.Disable);
            Change(ShellIntegration.ScanChange.Repair);
            check(notifications == beforeDisable + 1, "One refresh removes the scan commands");
            check(State() == ShellIntegration.MenuState.Off && ExplorerPaste.Inspect(test) == PasteMode.Ask,
                "Opt-out survives startup and keeps all transfer commands");

            using var other = test.CreateSubKey(background + @"\command");
            other.SetValue("", "other installation");
            using var managed = test.CreateSubKey(drive + @"\command");
            managed.SetValue("DelegateExecute", "external");
            check(!ShellIntegration.CanEnableScans(test, ""), "Portable scan opt-in refuses a mixed registration");
            Change(ShellIntegration.ScanChange.Repair);
            Change(ShellIntegration.ScanChange.Enable);
            Change(ShellIntegration.ScanChange.Disable);
            check(other.GetValue("") as string == "other installation" && managed.GetValue("DelegateExecute") as string == "external",
                "Other installations and delegated scan commands are preserved");
        }

        static async void TestPrompt(string output)
        {
            // Windows normally places TEMP under AppData, where moving files is deliberately blocked.
            // Use a fresh child of the caller's test directory for a real move between ordinary folders.
            string work = Path.Combine(output, "SpaceTide-transfer-" + Guid.NewGuid().ToString("N"));
            string key = @"Software\SpaceTide-TransferTest-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(output);
            var file = Path.Combine(output, "transfer-test.txt");
            int code = 1;
            void Check(bool ok, string test)
            {
                if (!ok) throw new InvalidOperationException(test);
                File.AppendAllText(file, "PASS  " + test + Environment.NewLine);
            }
            File.WriteAllText(file, "");
            try
            {
                var choices = new Settings();
                var appearance = new System.Collections.Generic.Dictionary<string, string>();
                choices.ReadTransferOptions(appearance);
                Check(choices.KeepMoveUndo, "Moves keep Undo history by default");
                appearance["KeepMoveUndo"] = "False";
                choices.ReadTransferOptions(appearance);
                Check(!choices.KeepMoveUndo && choices.VerifyMoves && !choices.SkipMoveFlush,
                    "Turning off move Undo keeps verification and write confirmation");
                appearance.Remove("KeepMoveUndo");
                choices.ReadTransferOptions(appearance);
                Check(choices.KeepMoveUndo, "Reloading preferences restores the default move Undo setting");
                foreach (string theme in new[] { "App", "System", "Dark", "Light" })
                    foreach (string bar in new[] { "App", "System", "Automatic", "Sweep", "Blocks", "Chomper", "Still" })
                    {
                        appearance["PasteTheme"] = theme;
                        appearance["PasteBar"] = bar;
                        choices.ReadTransferAppearance(appearance);
                        Check(choices.PasteTheme.ToString() == theme && choices.PasteBar.ToString() == bar &&
                            (theme == "System" || choices.DarkTransfer == (theme != "Light")), "Explorer appearance " + theme + " " + bar);
                    }
                // (Flow and Solid were the bars of earlier versions, and "Windows" is what they wrote for everybody who had chosen none:
                // an update must not leave its green bar in the window)
                foreach (string old in new[] { "Flow", "Solid", "Windows", "unknown" })
                {
                    appearance["PasteTheme"] = appearance["PasteBar"] = old;
                    choices.ReadTransferAppearance(appearance);
                    Check(choices.PasteTheme == TransferTheme.App && choices.PasteBar == TransferBar.App,
                        "Explorer appearance " + old + " becomes Same as SpaceTide");
                }
                appearance.Remove("PasteTheme");
                appearance.Remove("PasteBar");
                choices.ReadTransferAppearance(appearance);
                Check(choices.PasteTheme == TransferTheme.App && choices.PasteBar == TransferBar.App,
                    "Explorer appearance is Same as SpaceTide by default, its look and its bar");
                // Same as SpaceTide takes the app's Progress bars, whose Automatic is still while the task icons are.
                foreach (var (bar, style, icons, shown) in new[]
                {
                    (TransferBar.App, BarMotion.Automatic, TaskAnimation.Spinner, TransferBar.Sweep),
                    (TransferBar.App, BarMotion.Automatic, TaskAnimation.Still, TransferBar.Still),
                    (TransferBar.App, BarMotion.Chomper, TaskAnimation.Still, TransferBar.Chomper),
                    (TransferBar.App, BarMotion.Blocks, TaskAnimation.Pulse, TransferBar.Blocks),
                    (TransferBar.App, BarMotion.Still, TaskAnimation.Spinner, TransferBar.Still),
                    (TransferBar.Automatic, BarMotion.Chomper, TaskAnimation.Still, TransferBar.Still),
                    (TransferBar.Sweep, BarMotion.Chomper, TaskAnimation.Still, TransferBar.Sweep),
                    (TransferBar.System, BarMotion.Blocks, TaskAnimation.Spinner, TransferBar.System),
                })
                {
                    choices.PasteBar = bar;
                    choices.ProgressStyle = style;
                    choices.Animation = icons;
                    Check(choices.ShownBar == shown, $"Explorer bar {bar} with Progress bars {style} and task icons {icons} is {shown}");
                }
                // and the look it shows, dark or light, in colours a paste window can take; a look of the window's own: none
                choices.PasteTheme = TransferTheme.App;
                choices.Theme = ThemeMode.System;
                var darkLook = choices.TransferLook(true);
                var lightLook = choices.TransferLook(false);
                Check(darkLook?.Length == Settings.LookParts && lightLook?.Length == Settings.LookParts &&
                    darkLook.All(c => c <= 0xFFFFFF) && darkLook[0] != lightLook[0] &&
                    choices.AppLookText(true).Split(',').Length == Settings.LookParts,
                    "Same as SpaceTide sends the app's dark and light look as colours");
                choices.PasteTheme = TransferTheme.Dark;
                Check(choices.TransferLook(true) == null, "A transfer theme of its own sends no colours of the app");
                choices.Theme = ThemeMode.Classic;
                choices.PasteTheme = TransferTheme.App;
                // Compare with the actual Classic palette, including its adjustment for contrast against white lists.
                var classic = UI.Theme.Classic;
                var transfer = choices.TransferLook(false);
                Check(!choices.DarkTransfer && choices.TransferSquare && classic.Light &&
                    transfer[0] == (classic.Bg & 0xFFFFFF) && transfer[1] == (classic.Panel & 0xFFFFFF) &&
                    transfer[2] == (classic.Card & 0xFFFFFF) && transfer[7] == (classic.Text & 0xFFFFFF) &&
                    UI.Theme.Contrast(classic.Bg, classic.Card) >= 1.1,
                    "Same as SpaceTide in Classic is Classic, with its square corners");
                choices.PasteTheme = TransferTheme.Light;
                Check(!choices.TransferSquare, "A transfer theme of its own keeps round corners");
                Check(!WarmUp.Started && !StartupPreload.IsPending && Snapshots.ReadRetention == null, "No desktop warm-up, preload or history");
                Check(Settings.Disabled || Settings.ReadExclusions().Paths.SequenceEqual(IgnoredPaths.Current.Paths), "Transfer settings preserve exclusions");
                const string sample = @"C:\Photos\Lisbon 2026";
                Check(ShellIntegration.TransferRequest(new[] { ShellIntegration.CopyArg, sample }, out bool move, out string path) &&
                    !move && path == sample, "Paths with spaces are kept");
                Check(ShellIntegration.TransferRequest(new[] { ShellIntegration.MoveArg, sample }, out move, out path) &&
                    move && path == sample, "Move is a separate option");
                foreach (string invalid in new[] { @"C:", @"D:\", "notes", @"\\server\share", @"\\.\PhysicalDrive0" })
                    Check(ShellIntegration.TransferRequest(new[] { ShellIntegration.CopyArg, invalid }, out _, out path) &&
                        path == null, "Reject missing, relative, root or device paths");
                Check(ShellIntegration.TransferRequest(new[] { ShellIntegration.MoveArg, sample, @"D:\Music" }, out _, out path) &&
                    path == null, "Never accept a destination from the caller");
                Check(ShellIntegration.TransferRequest(new[] { ShellIntegration.PasteArg, @"C:\." }, out move, out path) &&
                    !move && path == @"C:\", "Paste accepts a drive root as a destination");
                Check(ShellIntegration.TransferRequest(new[] { ShellIntegration.PasteArg, @"\\server\share\." }, out _, out path) &&
                    path?.TrimEnd('\\') == @"\\server\share", "Paste accepts a share root as a destination");
                Check(ShellIntegration.TransferRequest(new[] { ShellIntegration.BatchPasteArg, @"\\server\share\." }, out move, out path) &&
                    !move && path?.TrimEnd('\\') == @"\\server\share", "Batch paste accepts a share root");
                foreach (string[] args1 in new[] { new[] { ShellIntegration.BatchPasteArg, sample, "/OverwriteOlder" }, new[] { "--explorer-paste" }, new[] { "--explorer-paste", "notes" },
                    new[] { "--explorer-paste", @"\\.\PhysicalDrive0" }, new[] { "--explorer-paste", sample, sample } })
                    Check(ShellIntegration.TransferRequest(args1, out _, out path) && path == null, "Reject invalid paste targets or extra arguments");

                using (var test = Registry.CurrentUser.CreateSubKey(key))
                {
                    var entries = new[]
                    {
                        (@"AllFilesystemObjects\shell\SpaceTide.Copy", "--explorer-copy", "%1"),
                        (@"AllFilesystemObjects\shell\SpaceTide.Move", "--explorer-move", "%1"),
                        (@"Directory\shell\SpaceTide.Paste", "--explorer-paste", @"%1\."),
                        (@"Drive\shell\SpaceTide.Paste", "--explorer-paste", @"%1\."),
                        (@"Directory\Background\shell\SpaceTide.Paste", "--explorer-paste", @"%V\."),
                        (@"Directory\shell\SpaceTide.PasteAll", "--explorer-paste-all", @"%1\."),
                        (@"Drive\shell\SpaceTide.PasteAll", "--explorer-paste-all", @"%1\."),
                        (@"Directory\Background\shell\SpaceTide.PasteAll", "--explorer-paste-all", @"%V\.")
                    };
                    using var migration = test.CreateSubKey("Upgrade");
                    using var other = migration.CreateSubKey(@"Directory\shell\Unrelated");
                    string exe = ShellIntegration.ExePath;
                    int notifications = 0;
                    void Migrate()
                    {
                        using var refresh = new ShellIntegration.MenuRefresh(() => notifications++);
                        ShellIntegration.RetireTransfers(migration, "", refresh);
                    }
                    void Legacy(int index, string program, string label = null)
                    {
                        var (keyName, arg, pattern) = entries[index];
                        using var verb = migration.CreateSubKey(keyName);
                        verb.SetValue("", label ?? (index == 0 ? "Copy" : index == 1 ? "Move" : index < 5 ? "Paste" : "Paste and replace") + " with SpaceTide…");
                        verb.SetValue("MultiSelectModel", "Single");
                        using var command = verb.CreateSubKey("command");
                        command.SetValue("", $"\"{program}\" {arg} \"{pattern}\"");
                    }
                    CheckScanCommands(test, exe, Check);
                    CheckPasteUpgrade(test, work, Check);
                    CheckPasteRecovery(test, work, Check);
                    CheckTrayCommands(test, Check);

                    Check(ExplorerPaste.Write(test, PasteMode.System) && ExplorerPaste.Inspect(test) == PasteMode.System,
                        "Removing Ctrl+V only removes this installation's shortcut");
                    test.SetValue("SpaceTidePaste", "another installation");
                    Check(!ExplorerPaste.Write(test, PasteMode.Ask) && !ExplorerPaste.Write(test, PasteMode.System) &&
                        ExplorerPaste.Inspect(test) == PasteMode.Other &&
                        (string)test.GetValue("SpaceTidePaste") == "another installation", "A foreign sign-in command is preserved");
                    test.DeleteValue("SpaceTidePaste");
                    Check(ExplorerPaste.Write(test, PasteMode.Ask) && ExplorerPaste.Inspect(test) == PasteMode.Ask &&
                        (string)test.GetValue("SpaceTidePaste") == $"\"{exe}\" --explorer-paste-keys", "Explicit opt-in registers the shortcut helper");
                    test.SetValue("OtherCopyTool", "another paste handler");
                    Check(ExplorerPaste.Write(test, PasteMode.SpaceTide) && ExplorerPaste.Inspect(test) == PasteMode.SpaceTide &&
                        (string)test.GetValue("SpaceTidePaste") == $"\"{exe}\" --explorer-paste-keys --default",
                        "Only an explicit Always use SpaceTide selection skips the chooser");
                    Check(ExplorerPaste.Listens(new[] { ExplorerPaste.Switch }) && ExplorerPaste.Listens(new[] { ExplorerPaste.Switch, ExplorerPaste.Direct }) &&
                        ExplorerPaste.Listens(new[] { exe, ExplorerPaste.Switch }, 1) && !ExplorerPaste.Listens(new[] { exe }, 1) &&
                        !ExplorerPaste.Listens(new[] { ExplorerPaste.Switch, "--scan" }) && !ExplorerPaste.Listens(new[] { ExplorerPaste.Switch, ExplorerPaste.Direct, "x" }) &&
                        !ExplorerPaste.Listens(new[] { ExplorerPaste.Direct }) && !ExplorerPaste.Listens(Array.Empty<string>()) &&
                        ExplorerPaste.Listens(new[] { ExplorerPaste.Wake }) && ExplorerPaste.Listens(new[] { exe, ExplorerPaste.Wake }, 1) &&
                        !ExplorerPaste.Listens(new[] { ExplorerPaste.Wake, ExplorerPaste.Direct }),
                        "Both sign-in commands and a paste's own start, and only they, start the listener before WPF and never the window");
                    Check(ExplorerPaste.Write(test, PasteMode.Ask) && ExplorerPaste.Inspect(test) == PasteMode.Ask &&
                        ExplorerPaste.Write(test, PasteMode.System) && ExplorerPaste.Inspect(test) == PasteMode.System &&
                        test.GetValue("SpaceTidePaste") == null && (string)test.GetValue("OtherCopyTool") == "another paste handler",
                        "Switching back to System paste removes only our helper and leaves other handlers intact");

                    using (var shell = test.CreateSubKey("DropHandlers"))
                    using (var refresh = new ShellIntegration.MenuRefresh(() => { }))
                    {
                        using var thirdParty = shell.CreateSubKey(@"Directory\shellex\DragDropHandlers\Other");
                        thirdParty.SetValue("", "existing");
                        ExplorerPaste.RegisterShell(shell, true, refresh);
                        ExplorerPaste.RegisterShell(shell, true, refresh);
                        const string ours = @"Directory\shellex\DragDropHandlers\Zitah.SpaceTide";
                        Check(shell.OpenSubKey(ours) != null && (string)thirdParty.GetValue("") == "existing",
                            "Register folder Paste beside another handler");
                        const string driveHook = @"Drive\shellex\DragDropHandlers\Zitah.SpaceTide";
                        const string folderHook = @"Folder\shellex\DragDropHandlers\Zitah.SpaceTide";
                        const string pasteId = "{9D87C608-50E3-49D8-B7DD-B34E9F7B56E1}";
                        using (var folder = shell.OpenSubKey(folderHook))
                            Check(folder?.GetValue("") as string == pasteId && shell.OpenSubKey(driveHook) == null,
                                "Drive roots use the Folder paste handler without a second Drive handler");
                        string current = Tree(shell);
                        using (var legacy = shell.CreateSubKey(driveHook)) legacy.SetValue("", pasteId);
                        Check(ExplorerPaste.EnsureShell(shell, refresh) && Tree(shell) == current,
                            "An in-place upgrade removes the obsolete Drive handler even when the DLL path is unchanged");
                        shell.DeleteSubKey(folderHook);
                        Check(ExplorerPaste.EnsureShell(shell, refresh) && Tree(shell) == current,
                            "A missing Folder handler is restored on startup");
                        using (var owner = shell.CreateSubKey(driveHook)) owner.SetValue("", "another handler");
                        string foreignDrive = Tree(shell);
                        Check(ExplorerPaste.EnsureShell(shell, refresh) && Tree(shell) == foreignDrive,
                            "Startup leaves another handler's Drive registration untouched");
                        ExplorerPaste.RegisterShell(shell, false, refresh);
                        using (var owner = shell.OpenSubKey(driveHook))
                            Check(owner?.GetValue("") as string == "another handler", "System paste leaves another Drive handler intact");
                        shell.DeleteSubKey(driveHook);
                        Check(shell.OpenSubKey(ours) == null && (string)thirdParty.GetValue("") == "existing",
                            "System paste removes only SpaceTide's shell extension");
                        using var occupied = shell.CreateSubKey(ours);
                        occupied.SetValue("", "foreign");
                        bool rejected = false;
                        try { ExplorerPaste.RegisterShell(shell, true, refresh); }
                        catch (IOException) { rejected = true; }
                        Check(rejected && (string)occupied.GetValue("") == "foreign" &&
                            shell.OpenSubKey(driveHook) == null && shell.OpenSubKey(folderHook) == null,
                            "Never replace another registration, even when it uses our handler name");
                    }

                    // Turning each Explorer command on and off leaves the registry as it was, emptied parent keys
                    // included. Keys another program fills stay. A registration left by a copy of SpaceTide that was
                    // moved or deleted can be replaced; one whose copy is still there cannot.
                    using (var clean = test.CreateSubKey("RoundTrip"))
                    using (var refresh = new ShellIntegration.MenuRefresh(() => { }))
                    {
                        using (var foreign = clean.CreateSubKey(@"Directory\shell\Other\command")) foreign.SetValue("", "other.exe");
                        string before = Tree(clean);
                        ShellIntegration.WriteScans(clean, "", ShellIntegration.ScanChange.Enable, refresh);
                        bool on = ShellIntegration.InspectScans(clean, "") == ShellIntegration.MenuState.On;
                        ShellIntegration.WriteScans(clean, "", ShellIntegration.ScanChange.Disable, refresh);
                        Check(on && Tree(clean) == before, "Turning SpaceTide… off leaves no keys behind and keeps another program's command");
                        ExplorerPaste.RegisterShell(clean, true, refresh);
                        bool registered = clean.OpenSubKey(@"Folder\shellex\DragDropHandlers\Zitah.SpaceTide") != null;
                        ExplorerPaste.RegisterShell(clean, false, refresh);
                        Check(registered && Tree(clean) == before, "System paste leaves no Explorer Paste keys behind");

                        const string server = @"CLSID\{9D87C608-50E3-49D8-B7DD-B34E9F7B56E1}\InprocServer32";
                        string gone = Path.Combine(Path.GetTempPath(), "spacetide-moved-" + Guid.NewGuid().ToString("N"));
                        using (var old = clean.CreateSubKey(server)) old.SetValue("", Path.Combine(gone, "SpaceTide.Explorer.dll"));
                        ExplorerPaste.RegisterShell(clean, true, refresh);
                        using (var now = clean.OpenSubKey(server))
                            Check(string.Equals(now?.GetValue("") as string, ExplorerPaste.Library, StringComparison.OrdinalIgnoreCase),
                                "Explorer Paste replaces the handler of a copy that was moved or deleted");
                        ExplorerPaste.RegisterShell(clean, false, refresh);
                        Check(Tree(clean) == before, "...and removes it again without leftovers");

                        test.SetValue("SpaceTidePaste", "\"" + Path.Combine(gone, "SpaceTide.exe") + "\" " + ExplorerPaste.Switch);
                        Check(ExplorerPaste.Inspect(test) == PasteMode.Other && ExplorerPaste.Stale(test) && ExplorerPaste.Write(test, PasteMode.Ask) &&
                            ExplorerPaste.Inspect(test) == PasteMode.Ask, "Settings can replace Ctrl+V held by a copy that was moved or deleted");
                        Directory.CreateDirectory(gone);
                        try
                        {
                            File.WriteAllText(Path.Combine(gone, "SpaceTide.exe"), "");
                            File.WriteAllText(Path.Combine(gone, "SpaceTide.Explorer.dll"), "");
                            test.SetValue("SpaceTidePaste", "\"" + Path.Combine(gone, "SpaceTide.exe") + "\" " + ExplorerPaste.Switch + " " + ExplorerPaste.Direct);
                            using (var old = clean.CreateSubKey(server)) old.SetValue("", Path.Combine(gone, "SpaceTide.Explorer.dll"));
                            bool refused = false;
                            try { ExplorerPaste.RegisterShell(clean, true, refresh); }
                            catch (IOException) { refused = true; }
                            Check(!ExplorerPaste.Stale(test) && !ExplorerPaste.Write(test, PasteMode.Ask) && refused,
                                "...but never one whose copy is still there");
                        }
                        finally { Directory.Delete(gone, true); }
                        test.DeleteValue("SpaceTidePaste", false);
                    }

                    // Exercise migration without the deliberately foreign scan commands above.
                    for (int i = 0; i < entries.Length; i++)
                        Legacy(i, i < 2 ? exe : Path.Combine(Path.GetDirectoryName(exe), i < 5 ? "SpaceTideHelper.exe" : "SpaceTide.Paste.exe"));
                    Migrate();
                    Check(entries.All(entry => migration.OpenSubKey(entry.Item1) == null) && notifications == 1,
                        "Remove all eight preview verbs, including both old helpers, in one refresh");
                    Check(ExplorerPaste.Inspect(migration) == PasteMode.System,
                        "An upgrade never silently starts a keyboard helper");
                    Check(ShellIntegration.InspectScans(migration, "") == ShellIntegration.MenuState.On, "The old source pair becomes one Explore command");
                    ShellIntegration.WriteScans(migration, "", ShellIntegration.ScanChange.Disable);
                    Migrate();
                    Check(ShellIntegration.InspectScans(migration, "") == ShellIntegration.MenuState.Off, "A removed Explore command stays off");
                    Check(notifications == 1, "No idle menu refresh");
                    Legacy(1, exe);
                    Legacy(2, "another installation");
                    Legacy(3, exe, "Edited");
                    Legacy(4, exe);
                    Legacy(5, exe);
                    Legacy(6, exe);
                    using (var hidden = migration.OpenSubKey(entries[4].Item1, true)) hidden.SetValue("LegacyDisable", "");
                    using (var delegated = migration.OpenSubKey(entries[5].Item1 + @"\command", true)) delegated.SetValue("DelegateExecute", "external");
                    migration.DeleteSubKeyTree(entries[6].Item1 + @"\command");
                    Migrate();
                    Check(migration.OpenSubKey(entries[1].Item1) == null && Enumerable.Range(2, 5).All(i => migration.OpenSubKey(entries[i].Item1) != null) &&
                        migration.OpenSubKey(@"Directory\shell\Unrelated") != null, "Preserve foreign, edited, hidden, delegated, incomplete and unrelated entries");
                    // Another portable preview can still be installed. Only the
                    // explicit Settings action may retire its original static verbs.
                    const string older = @"D:\Old portable\SpaceTide.exe";
                    void OlderVerb(int i, string target)
                    {
                        Legacy(i, target);
                        using var verb = migration.OpenSubKey(entries[i].Item1, true);
                        verb.SetValue("Icon", "\"" + older + "\",0");
                        verb.SetValue("NeverDefault", "");
                        verb.SetValue("NoWorkingDirectory", "");
                    }
                    void RemoveOld()
                    {
                        using var refresh = new ShellIntegration.MenuRefresh(() => notifications++);
                        ShellIntegration.LegacyTransfers(migration, "", refresh);
                    }
                    for (int i = 0; i < entries.Length; i++)
                    {
                        migration.DeleteSubKeyTree(entries[i].Item1, false);
                        OlderVerb(i, i < 4 ? older : i < 6 ? @"D:\Old portable\SpaceTideHelper.exe" : @"D:\Old portable\SpaceTide.Paste.exe");
                    }
                    ShellIntegration.WriteScans(migration, "", ShellIntegration.ScanChange.Enable);
                    ExplorerPaste.Write(migration, PasteMode.Ask);
                    Migrate();
                    Check(ShellIntegration.LegacyTransfers(migration, "") && entries.All(e => migration.OpenSubKey(e.Item1) != null),
                        "Offer cleanup of another preview without removing its commands on startup");
                    int beforeCleanup = notifications;
                    RemoveOld();
                    RemoveOld();
                    Check(!ShellIntegration.LegacyTransfers(migration, "") && entries.All(e => migration.OpenSubKey(e.Item1) == null) &&
                        notifications == beforeCleanup + 1 && ExplorerPaste.Inspect(migration) == PasteMode.Ask &&
                        ShellIntegration.InspectScans(migration, "") == ShellIntegration.MenuState.On,
                        "Remove only the eight old commands once, keeping Explore and the paste chooser");
                    OlderVerb(0, @"D:\Other\SpaceTide.exe");
                    OlderVerb(1, older);
                    using (var custom = migration.OpenSubKey(entries[1].Item1, true)) custom.SetValue("Custom", "keep");
                    OlderVerb(2, older);
                    using (var custom = migration.OpenSubKey(entries[2].Item1 + @"\command", true)) custom.SetValue("DelegateExecute", "external");
                    OlderVerb(7, older);
                    ShellIntegration.WriteScans(migration, "", ShellIntegration.ScanChange.Disable);
                    Check(ShellIntegration.LegacyTransfers(migration, ""), "A leftover Paste and Replace command alone offers cleanup");
                    RemoveOld();
                    Check(!ShellIntegration.LegacyTransfers(migration, "") && migration.OpenSubKey(entries[7].Item1) == null &&
                        entries.Take(3).All(e => migration.OpenSubKey(e.Item1) != null) && migration.OpenSubKey(@"Directory\shell\Unrelated") != null &&
                        ShellIntegration.InspectScans(migration, "") == ShellIntegration.MenuState.Off,
                        "Cleanup preserves mismatched, modified and delegated commands and leaves Explore disabled");
                    Check(ExplorerPaste.FileView("CabinetWClass", "DirectUIHWND") && ExplorerPaste.FileView("WorkerW", "SysListView32") &&
                        !ExplorerPaste.FileView("CabinetWClass", "Edit") && !ExplorerPaste.FileView("CabinetWClass", "SysTreeView32") &&
                        !ExplorerPaste.FileView("Notepad", "DirectUIHWND"), "Only file views, not editors, navigation trees or other applications");
                }

                Cli.DropFixtures.Run(ReadDrop, Check);
                Check(ExplorerFolder.FromView(Path.GetFullPath(output))?.Path == Path.GetFullPath(output).TrimEnd('\\') &&
                    ExplorerFolder.FromView(Path.GetFullPath(file)) == null && ExplorerFolder.FromView("relative.zip") == null,
                    "Explorer only passes directory views to the desktop shortcut");
                Check(!new ExplorerFolder(Path.GetFullPath(output)).AccessDenied(), "The desktop shortcut can add a file to its test folder");
                var incomplete = Files(new[] { sample, "", @"C:\Photos\Tokyo" }, 2, 0, 0, 0);
                Check(FromClipboard(incomplete, FileDrop.Read(incomplete, convert: false), sample, null) == null &&
                    FromClipboard(incomplete, sample) == null &&
                    FromClipboard(Files(new[] { sample + "\0" + sample }), sample) == null,
                    "Reject empty and embedded-null entries without taking part of a managed selection");
                Check(FromClipboard(new DataObject(DataFormats.UnicodeText, sample), sample) == null &&
                    FromClipboard(Files(new[] { sample, "relative" }), sample) == null &&
                    FromClipboard(Files(Array.Empty<string>()), sample) == null, "Reject text, incomplete and empty selections");
                foreach (byte[] effect in new[] { Array.Empty<byte>(), new byte[] { 2 }, new byte[] { 3, 0, 0, 0 } })
                {
                    var safe = FromClipboard(Files(new[] { sample }, effect), sample);
                    Check(!safe._move, "No implicit move");
                    safe.Close();
                }

                TransferWindow Open(string source, bool moving)
                {
                    var window = new TransferWindow(source, moving) { ShowActivated = false };
                    window.Show();
                    return window;
                }

                async Task Picture(Window window, string name)
                {
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    window.UpdateLayout();
                    var frame = (FrameworkElement)window.Content;
                    var bmp = new RenderTargetBitmap((int)Math.Ceiling(frame.ActualWidth * 1.5),
                        (int)Math.Ceiling(frame.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
                    bmp.Render(frame);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bmp));
                    using var stream = File.Create(Path.Combine(output, name + ".png"));
                    encoder.Save(stream);
                }

                bool savedVerifyMoves = Settings.Current.VerifyMoves;
                try
                {
                    Settings.Current.VerifyMoves = false;
                    var optional = new PasteChoice(new[] { @"D:\Example.txt" }, 0, @"E:\Archive", true);
                    Check(optional.Verify.IsEnabled && optional.Verify.IsChecked == false, "A move can opt into verification when the default is off");
                    optional.Verify.IsChecked = true;
                    Check(!Settings.Current.VerifyMoves, "One move does not change Settings");
                    optional.Close();
                }
                finally { Settings.Current.VerifyMoves = savedVerifyMoves; }

                // Copied into the folder they are in: the question says what the paste makes, and offers no Replace.
                foreach (var picked in new[] { new[] { @"Q:\Notes\Example.txt" }, new[] { @"Q:\Notes\Example.txt", @"Q:\Notes\Album" } })
                {
                    var beside = new PasteChoice(picked, picked.Length - 1, @"Q:\Notes", false);
                    var options = beside.Options.Children.OfType<System.Windows.Controls.Button>().ToList();
                    string said = picked.Length == 1 ? string.Format(Words.Get("Create a copy in the same folder, named {0}."), "Example (2).txt")
                        : Words.Get("Create a numbered copy of each in the same folder.");
                    Check(options.Count == 2 && System.Windows.Automation.AutomationProperties.GetName(options[0]) == Words.Get("Paste with SpaceTide…") &&
                        System.Windows.Automation.AutomationProperties.GetHelpText(options[0]) == said &&
                        System.Windows.Automation.AutomationProperties.GetName(options[1]) == Words.Get("Paste with File Explorer"),
                        "A copy into its own folder is said to make " + (picked.Length == 1 ? "a named copy" : "numbered copies") + ", with nothing to replace");
                    beside.Close();
                }

                // What was picked, never item by item: how many files and folders, and where they come from (the folder
                // they are in, or several), in a window as small for 50,000 items as for 7.
                double summaryHeight = 0;
                foreach (bool cut in new[] { false, true })
                {
                    string[] shown = { @"D:\Photos\Annual collections\Canada\Pictures\Coast & Harbor.jpg", @"D:\Photos\Spring\Trip notes.txt",
                        @"D:\Photos\Annual collections\Japan\Pictures\Coast & Harbor.jpg", @"D:\Photos\Autumn\Mountains.png",
                        @"D:\Photos\Autumn\Archive", @"D:\Photos\旅行\海岸线.png", @"D:\Résumé.pdf" };
                    var paths = cut ? Enumerable.Range(1, 50000).Select(i => $@"D:\Photos\Album\Photo {i}.jpg").ToArray() : shown;
                    int folders = cut ? 0 : 1;
                    var chooser = new PasteChoice(paths, folders, @"E:\Photo archive", cut)
                    {
                        ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000
                    };
                    chooser.Show();
                    try
                    {
                        await Picture(chooser, cut ? "cut-summary" : "paste-summary");
                        var panel = (System.Windows.Controls.StackPanel)((System.Windows.Controls.Border)chooser.Content).Child;
                        var cells = chooser.Locations.Children.OfType<System.Windows.Controls.TextBlock>()
                            .Select(c => c.Text).ToArray();
                        string said = ((System.Windows.Controls.DockPanel)((System.Windows.Controls.Border)panel.Children[0]).Child).Children.OfType<System.Windows.Controls.TextBlock>().Single().Text;
                        Check(said == string.Format(Words.Get(cut ? "Move {0}" : "Copy {0}"), cut ? Views.ToolList.Count(50000, "file", "files") :
                            string.Format(Words.Get("{0} and {1}"), Views.ToolList.Count(6, "file", "files"), Views.ToolList.Count(1, "folder", "folders"))) &&
                            cells.SequenceEqual(new[] { Words.Get("Source"), cut ? @"D:\Photos\Album" : Words.Get("Several folders"),
                                Words.Get("Destination"), @"E:\Photo archive" }) &&
                            !panel.Children.OfType<System.Windows.Controls.ItemsControl>().Any(),
                            "The paste question says how many files and folders, from where and to where, without a row per item, for " + chooser.Title);
                        if (cut) Check(Math.Abs(chooser.ActualHeight - summaryHeight) < 1, "The question is as tall for 50,000 items as for 7");
                        summaryHeight = chooser.ActualHeight;
                    }
                    finally { chooser.Close(); }
                }
                var unknown = new PasteChoice(new[] { @"D:\Photos\One.jpg", @"D:\Photos\Two" }, -1, @"E:\Photo archive", false);
                Check(unknown.Title == string.Format(Words.Get("Copy {0}"), Views.ToolList.Count(2, "item", "items")),
                    "Items whose kinds File Explorer did not say are called items");
                unknown.Close();

                foreach (bool cut in new[] { false, true })
                {
                    const string longSource = @"C:\Projects\Summer collection\Originals\Camera uploads\Day one\Morning walk\Sunrise over the bay.jpg";
                    const string longTarget = @"D:\Archive\Team photos\Summer collection\Selected pictures\For the exhibition\Gallery prints\Panoramas";
                    var chooser = new PasteChoice(new[] { longSource }, 0, longTarget, cut)
                    {
                        ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000
                    };
                    chooser.Show();
                    try
                    {
                        await Picture(chooser, cut ? "cut-locations" : "paste-locations");
                        var grid = chooser.Locations;
                        var cells = grid.Children.OfType<System.Windows.Controls.TextBlock>().ToArray();
                        Rect FirstLine(string text)
                        {
                            var cell = cells.Single(c => c.Text == text);
                            // BaselineOffset refers to the last line when the path wraps.
                            var first = cell.ContentStart.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward);
                            return new Rect(cell.TranslatePoint(first.TopLeft, grid), first.Size);
                        }
                        var from = FirstLine(longSource);
                        var to = FirstLine(longTarget);
                        var sourceLabel = FirstLine(Words.Get("Source"));
                        var targetLabel = FirstLine(Words.Get("Destination"));
                        Check(from.X == to.X && from.Y == sourceLabel.Y && from.Height == sourceLabel.Height &&
                            to.Y == targetLabel.Y && to.Height == targetLabel.Height &&
                            to.Y > from.Y && cells.Count(c => c.ToolTip as string == c.Text && c.ActualHeight > c.FontSize * 2) == 2,
                            "Wrapped source and destination share a column and align with their labels for " + chooser.Title);
                    }
                    finally { chooser.Close(); }
                }

                foreach (var answer in new[] { PasteChoice.Action.Cancel, PasteChoice.Action.Explorer, PasteChoice.Action.Paste, PasteChoice.Action.Replace })
                {
                    var chooser = new PasteChoice(new[] { @"D:\Photos\2026\Lisbon.jpg" }, 0, @"E:\Photo archive", answer == PasteChoice.Action.Replace)
                    {
                        ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000
                    };
                    bool pictured = false;
                    chooser.ContentRendered += async (s, e) =>
                    {
                        if (answer == PasteChoice.Action.Paste)
                        {
                            await Picture(chooser, "paste-choice");
                            pictured = true;
                            Check(chooser.Verify.IsChecked == Settings.Current.PasteVerify, "Chooser starts from the copy verification setting");
                            chooser.Verify.IsChecked = !Settings.Current.PasteVerify;
                        }
                        if (answer == PasteChoice.Action.Replace) await Picture(chooser, "cut-choice");
                        if (answer == PasteChoice.Action.Cancel) { chooser.Close(); return; }
                        var buttons = chooser.Options.Children.OfType<System.Windows.Controls.Button>().ToArray();
                        Check(buttons.Select(b => System.Windows.Automation.AutomationProperties.GetName(b)).SequenceEqual(
                            new[] { "Paste with SpaceTide…", "Paste and Replace with SpaceTide…", "Paste with File Explorer" }),
                            "SpaceTide choices come first and System paste is last for " + chooser.Title);
                        var button = buttons[answer == PasteChoice.Action.Paste ? 0 : answer == PasteChoice.Action.Replace ? 1 : 2];
                        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    };
                    bool accepted = chooser.ShowDialog() == true;
                    Check(chooser.Choice == answer && accepted == (answer != PasteChoice.Action.Cancel) &&
                        (answer != PasteChoice.Action.Paste || pictured && chooser.Verify.IsChecked != Settings.Current.PasteVerify) &&
                        (answer != PasteChoice.Action.Replace || chooser.Verify.IsChecked == true && !chooser.Verify.IsEnabled), "Paste chooser " + answer);
                }
                var generation = Environment.GetEnvironmentVariable(ShellIntegration.ClipboardGeneration);
                var pasteFrame = Environment.GetEnvironmentVariable(ShellIntegration.PasteFrame);
                try
                {
                    Environment.SetEnvironmentVariable(ShellIntegration.ClipboardGeneration, "73");
                    Environment.SetEnvironmentVariable(ShellIntegration.PasteFrame, "73:1234");
                    Check(ShellIntegration.PasteInFront(new IntPtr(1234)), "A paste can show progress over the requesting Explorer window");
                    Check(!ShellIntegration.PasteInFront(new IntPtr(4321)) && !ShellIntegration.PasteInFront(IntPtr.Zero),
                        "Switching away before progress appears keeps the paste in the background");
                    Environment.SetEnvironmentVariable(ShellIntegration.ClipboardGeneration, "74");
                    Check(!ShellIntegration.PasteInFront(new IntPtr(1234)), "A different paste cannot reuse an earlier focus request");
                    Environment.SetEnvironmentVariable(ShellIntegration.ClipboardGeneration, "0");
                    Check(!ShellIntegration.ClipboardMatches(), "A stale or invalid clipboard generation never starts a paste");
                }
                finally
                {
                    Environment.SetEnvironmentVariable(ShellIntegration.ClipboardGeneration, generation);
                    Environment.SetEnvironmentVariable(ShellIntegration.PasteFrame, pasteFrame);
                }

                var paste = FromClipboard(Files(new[] { sample, @"C:\Photos\Tokyo", @"C:\Photos\Itinerary.pdf" }, 5, 0, 0, 0), @"E:\Photo archive");
                paste.ShowActivated = false;
                paste.Show();
                await Picture(paste, "paste");
                Check(paste.Headline.Text == Views.ToolList.Count(3, "item", "items") && paste.Origin.Text == @"C:\Photos",
                    "The destination prompt says how many items were picked and the folder they are in");
                paste.BeginProgress(paste.Destination.Text);
                await Picture(paste, "paste-progress");
                Check(paste.Meter.IsVisible && paste.Origin.Text.Contains(paste.Destination.Text) && !paste.FilesToggle.IsVisible,
                    "Progress keeps the destination visible, and offers the files only once they are known");
                paste.Close();

                var movePreview = Open(sample, true);
                movePreview.Destination.Text = @"E:\Photo archive";
                await Picture(movePreview, "move");
                Check(!movePreview.FastCopy.IsVisible, "Moves never offer background writes");
                movePreview.Close();

                var plain = Open(sample, false);
                plain.Destination.Text = @"E:\Photo archive";
                Check(plain.Verify.IsChecked == false && plain.Verify.IsEnabled, "Verification is opt-in for copies");
                await Picture(plain, "choose");
                Check(!plain.FastCopy.IsVisible, "Copies finish early by default, so Fast copy is not offered");
                plain.Close();
                // (one who chose in Settings to wait for the drive is offered Fast copy for one copy)
                Settings.Current.CopyWaitForDrive = true;
                var preview = Open(sample, false);
                preview.Destination.Text = @"E:\Photo archive";
                Check(preview.FastCopy.IsVisible && preview.FastCopy.IsChecked == false, "Fast copy starts off when copies wait for the drive");
                Check(Cli.CopyPageCheck.ChooseBackgroundWrites(preview.FastCopy, false), "Declining the warning leaves background writes off");
                Check(Cli.CopyPageCheck.ChooseBackgroundWrites(preview.FastCopy, true), "Background writes require approval");
                await Picture(preview, "fast-copy");
                Check(preview.FastCopy.IsVisible && preview.FastCopy.IsEnabled, "Background writes are opt-in for copies without read-back");
                preview.Verify.IsChecked = true;
                await preview.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Check(!preview.FastCopy.IsVisible, "Verification hides background writes");
                Settings.Current.CopyWaitForDrive = false;
                var active = new Core.Copy.CopyProgress();
                preview.VerifyAfter.Begin(active, false, true);
                Check(preview.VerifyAfter.IsEnabled && preview.VerifyAfter.IsChecked == true && active.ToBeChecked, "With Auto verify a copy starts with its check chosen");
                preview.VerifyAfter.ClickForTest();
                Check(preview.VerifyAfter.IsChecked == false && !active.ToBeChecked, "One copy can still leave its check out");
                preview.VerifyAfter.Begin(active, false, false);
                preview.BeginProgress(preview.Destination.Text);
                preview.Pause.Visibility = Visibility.Visible;
                preview.Display("Copying", 0.64, "1,536 of 2,400 files done, 15.4 GB of 24 GB", "412 MB/s", "about 21 s left");
                await Picture(preview, "copying");
                preview.VerifyAfter.ClickForTest();
                Check(preview.VerifyAfter.IsChecked == true && active.CloseVerificationChoice(), "Progress checkbox opts into final verification");
                preview.VerifyAfter.Refresh();
                Check(!preview.VerifyAfter.IsEnabled, "Verification is locked once the pass starts");
                preview.Display(Words.Get("Verifying"), 0.25, "600 of 2,400 files checked, 6 GB of 24 GB", "320 MB/s", "about 58 s left");
                await Picture(preview, "verifying");
                preview.TogglePause(null, null);
                Check(preview._pause.Paused, "Pause");
                await Picture(preview, "paused");
                preview.TogglePause(null, null);
                Check(!preview._pause.Paused, "Resume");
                // Done in the same window: the heading, the bar, the count with the speed and the time keep their places,
                // and only their words and the buttons change; what there is to read comes where the choices were.
                preview.Ended("2,400 of 2,400 files done, 24 GB of 24 GB", string.Format(Words.Get("{0} on average"), "398 MB/s"),
                    "1 min 2 s", 1, well: true, trouble: false);
                preview.Finish(Words.Get("Verified"), string.Format(Words.Get("Every copy was verified in {0}."), "58 s"));
                await Picture(preview, "copied");
                Check(preview.Meter.IsVisible && preview.Summary.IsVisible && !preview.Pause.IsVisible && !preview.VerifyAfter.IsVisible &&
                    preview.Percent.Text == "100%" && preview.Bar.Value == 1 && (string)preview.Cancel.Content == Words.Get("OK") &&
                    preview.Clock.Text == "1 min 2 s",
                    "A finished transfer keeps its progress in its window: the full bar, the count, its speed on average and the time it took");
                preview.Close();

                Directory.CreateDirectory(work);
                string programs = Directory.CreateDirectory(Path.Combine(work, "Programs")).FullName;
                string desktop = Path.Combine(programs, "SpaceTide.exe");
                File.Copy(typeof(TransferWindow).Assembly.Location, desktop);
                Check(ShellIntegration.PasteProgram(desktop) == desktop, "A missing Paste helper falls back to the desktop app");
                File.Copy(desktop, Path.Combine(programs, "SpaceTideHelper.exe"));
                Check(ShellIntegration.PasteProgram(desktop) == desktop, "A renamed desktop executable cannot serve as the Paste helper");
                string source = Path.Combine(work, "Photo folder");
                string target = Path.Combine(work, "Archive");
                Directory.CreateDirectory(source);
                Directory.CreateDirectory(target);
                string photo = Path.Combine(source, "notes.txt");
                string destination = Path.Combine(target, "Photo folder", "notes.txt");
                File.WriteAllText(photo, "fixture data");
                string here = Directory.CreateDirectory(Path.Combine(work, "In place")).FullName;
                string original = Path.Combine(here, "notes.txt");
                File.WriteAllText(original, "keep me");
                var duplicate = FromClipboard(Files(new[] { original }), here);
                duplicate.ConfigurePaste(applyToAll: false, ask: true, report: true);
                duplicate.ShowActivated = false;
                duplicate.Show();
                await duplicate.Transfer();
                Check(duplicate._finished && File.ReadAllText(original) == "keep me" &&
                    File.ReadAllText(Path.Combine(here, "notes (2).txt")) == "keep me",
                    "Pasting a copied file into its own folder keeps the original and numbers the copy");
                duplicate.Close();
                // Verify, on a finished copy that was not checked: offered beside OK, it checks the copy in the same window,
                // each file shown checked in its list, and is then no longer offered.
                var notChecked = FromClipboard(Files(new[] { original }), Directory.CreateDirectory(Path.Combine(work, "Checked later")).FullName);
                notChecked.ConfigurePaste(applyToAll: false, ask: true, report: true);
                notChecked.Verify.IsChecked = false;
                notChecked.ShowActivated = false;
                notChecked.Show();
                await notChecked.Transfer();
                bool offered = notChecked._finished && notChecked.Recheck.IsVisible && notChecked._checkable != null &&
                    !notChecked.Report.Text.Contains(Words.Get("Every copy was verified."));
                await Picture(notChecked, "copied-not-checked");
                // (a copy changed since: its check fails, counts the file once, and Verify is offered again, as TeraCopy
                // lets one verify again)
                string checkedCopy = Path.Combine(work, "Checked later", "notes.txt");
                void Flip()
                {
                    using var copy = File.Open(checkedCopy, FileMode.Open, FileAccess.ReadWrite);
                    int first = copy.ReadByte();
                    copy.Position = 0;
                    copy.WriteByte((byte)(first ^ 1));
                }
                Flip();
                await notChecked.CheckCopies();
                Check(offered && notChecked._finished && notChecked.Recheck.IsVisible && notChecked._checkable != null &&
                    notChecked.FilePanel.State(0) == Words.Get("Failed") &&
                    notChecked.Count.Text.StartsWith(string.Format(Words.Get("{0} of {1} file done"), "1", "1") + ",", StringComparison.Ordinal),
                    "Verify that finds a copy changed since counts its file once, and is offered again: " + notChecked.Count.Text);
                Flip();
                // (checked again while a write check still holds the copy, as one does a large file on a hard drive for
                // seconds after a copy that finished early: the check waits for it, and passes)
                var holding = new FileStream(checkedCopy, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                notChecked._confirming = Task.Run(async () =>
                {
                    await Task.Delay(1500);
                    holding.Dispose();
                });
                var repeatCheck = notChecked.CheckCopies();
                bool ready = notChecked._copied.Progress.Phase != 4 && notChecked.FilePanel.State(0) == Words.Get("Done");
                await repeatCheck;
                Check(ready, "A new verification waiting for writes shows neither the last pass's counters nor its failed row");
                Check(offered && notChecked._finished && !notChecked.Recheck.IsVisible && notChecked._checkable == null &&
                    (string)notChecked.Cancel.Content == Words.Get("OK") && notChecked.FilePanel.Count == 1 &&
                    notChecked.FilePanel.State(0) == Words.Get("Verified") &&
                    notChecked.Report.Text.StartsWith(Words.Get("Every copy was verified in {0}.").Split('{')[0], StringComparison.Ordinal),
                    "Verify on a finished copy waits for its write check, checks it in its window, shows each file checked, " +
                    "and is then no longer offered");
                notChecked.Close();
                string[] selection = { Path.Combine(work, "One.txt"), Path.Combine(work, "Two.txt") };
                foreach (string item in selection) File.WriteAllText(item, Path.GetFileName(item));
                foreach (bool cut in new[] { false, true })
                {
                    string to = Directory.CreateDirectory(Path.Combine(work, cut ? "Cut" : "Copy")).FullName;
                    var files = Files(selection, (byte)(cut ? 2 : 5), 0, 0, 0, 0, 0, 0, 0);
                    var window = FromClipboard(files, FileDrop.Read(files, convert: false), to, null);
                    window.ConfigurePaste(applyToAll: false, ask: true, report: true);
                    Check(window.ShowActivated, "A requested destination prompt opens ready for input");
                    window.ShowActivated = false;
                    window.Show();
                    Check(window._move == cut && window.Destination.Text == to && window.Verify.IsChecked == cut &&
                        window.Verify.IsEnabled != cut && !Directory.EnumerateFileSystemEntries(to).Any() && selection.All(File.Exists),
                        "Paste waits for confirmation with the intended operation and destination");
                    await window.Transfer();
                    Check(window._finished && selection.All(x => File.Exists(x) != cut &&
                        File.ReadAllText(Path.Combine(to, Path.GetFileName(x))) == Path.GetFileName(x)), cut ? "Paste cut files" : "Paste copied files");
                    Check(window.Origin.Text == Views.ToolList.Count(2, "item", "items") + "  →  " + to && window.FilesToggle.IsVisible &&
                        window.FilePanel.IsVisible == Settings.Current.PasteShowFiles,
                        "Results say what was picked and where it went, and keep Show activity with the list as it was, for " + window.Title);
                    window.Close();
                }

                // Show activity: the full paths, then every file of the running transfer, read from its plan, under the graph of
                // its speed so far.
                // A file that waits or is being copied can be skipped; one that is done cannot.
                {
                    string trip = Directory.CreateDirectory(Path.Combine(work, "Trip photos")).FullName;
                    foreach (string day in new[] { "Day 1", "Day 2", "Day 3" })
                    {
                        string folder = Directory.CreateDirectory(Path.Combine(trip, day)).FullName;
                        for (int n = 1; n <= 12; n++) File.WriteAllText(Path.Combine(folder, $"IMG_{day[4]}{n:00}.jpg"), new string('x', n * 700));
                    }
                    string into = Directory.CreateDirectory(Path.Combine(work, "Photo archive")).FullName;
                    var plan = Core.Copy.CopyPlan.Make(new[] { trip }, into, Core.Copy.CopyClash.Skip, 2, System.Threading.CancellationToken.None);
                    var copying = new Core.Copy.CopyProgress { Phase = 1 };
                    // (15 files done, the 15th of them failed, the 16th being copied)
                    int row = 0;
                    (int, long) busy = (-1, 0), following = (-1, 0);
                    for (int d = 0; d < plan.Folders; d++)
                        for (int i = 0; i < plan.Count[d]; i++, row++)
                        {
                            int at = plan.First[d] + i;
                            if (row < 15) plan.Parts[plan.PartOf[d]].Result[at] = row == 14 ? Core.Copy.CopyPlan.Failed : Core.Copy.CopyPlan.Copied;
                            if (row == 15) busy = (d, Core.Copy.CopyPlan.Key(plan.PartOf[d], at));
                            if (row == 16) following = (d, Core.Copy.CopyPlan.Key(plan.PartOf[d], at));
                        }
                    Core.Copy.CopyRun.WorkingForTests(plan, copying, busy);
                    var rows = new TransferRows(plan, copying);
                    var speed = new TransferSpeed();
                    for (int k = 0; k < 68; k++) speed.Add(k * 0.15, 1e6 * (380 + 50 * Math.Sin(k / 5.0) - (k > 40 && k < 48 ? 160 : 0)));
                    var shown = Open(trip, false);
                    shown.Destination.Text = into;
                    shown.BeginProgress(into);
                    shown.Pause.Visibility = Visibility.Visible;
                    shown.Display(Words.Get("Copying"), 0.42, "15 of 36 files done, 101 KB of 273 KB", "412 MB/s", "about 21 s left");
                    shown.FilePanel.Show(rows, speed, false);
                    shown.FilesToggle.Visibility = Visibility.Visible;
                    await shown.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    double small = shown.ActualHeight, top = shown.Top;
                    shown.ToggleFiles(null, null);
                    await shown.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var files = shown.FilePanel;
                    Check(files.IsVisible && shown.ActualHeight > small + 200 &&
                        (shown.Top == top || shown.Top + shown.ActualHeight <= SystemParameters.WorkArea.Bottom + 1) && files.Count == 36 && files.Current == 15 && files.Top == 13 &&
                        files.State(3) == Words.Get("Done") && files.State(14) == Words.Get("Failed") && files.State(15) == Words.Get("Copying") &&
                        files.State(20) == Words.Get("Waiting") && shown.FilesWord.Text == Words.Get("Hide activity"),
                        "Show activity lists every file of the transfer from its plan below the buttons, keeps the one being copied in view and says what became of each");
                    foreach (double width in new[] { 64d, 130d })
                    {
                        var name = files.NameBoundsForTest("A long filename.WWWWWWWWWW", width);
                        Check(name.Width > 0 && name.Left >= 0 && name.Right <= width,
                            $"A file extension wider than its column stays inside the name's {width} pixels");
                    }
                    files.ScrollTo(10);
                    files.Unpick();
                    files.Refresh();
                    Check(files.Top == 10 && files.Current == 15, "A file already in view stays where it is on the page");
                    files.Pick(31);
                    files.Refresh();
                    Check(files.Top == 26 && files.Picked == 31, "The list stays on the picked file as copying continues");
                    files.Unpick();
                    files.Refresh();
                    Check(files.Top == 13, "The list follows again once the file in progress is out of view and nothing is picked");
                    Check(files.Paths.IsVisible && files.Paths.Text == trip + "\n→ " + into &&
                        files.Children[0] == files.Paths && files.Paths.TranslatePoint(new Point(), files).Y == files.Paths.Margin.Top,
                        "Show activity starts with the full paths, what was picked and where it goes: " + files.Paths.Text);
                    string saved = Path.Combine(App.DataDir, "settings.ini");
                    var next = Open(trip, false);
                    Settings.Current.WaitForSave();   // The next window uses the setting at once. The file is written in the background.
                    Check(Settings.Current.PasteShowFiles && File.Exists(saved) && File.ReadAllText(saved).Contains("PasteShowFiles=True") &&
                        next.FilesWord.Text == Words.Get("Hide activity"),
                        "Show activity is kept for the next transfer, as Windows keeps its details");
                    next.Close();
                    files.Pick(17);
                    Check(files.Skip.IsEnabled && files.SkipPicked() && files.State(17) == Words.Get("Skipped") && files.Picked < 0,
                        "A waiting file picked in the list is skipped, and the list follows the copy again");
                    files.Refresh();
                    await Picture(shown, "files");
                    // The graph is the last minute of copying: two seconds in, what there is fills its width; a minute and a
                    // half in, it shows the last minute (here a slower stretch while another transfer used the drive).
                    var early = new TransferSpeed();
                    for (int k = 1; k <= 14; k++) early.Add(k * 0.15, 1e6 * (95 + 2 * Math.Sin(k / 2.0)));
                    var points = new float[TransferSpeed.Values];
                    int view = -1;
                    Check(early.ReadChanges(points, false, ref view) > 0 && early.ReadChanges(points, false, ref view) < 0 &&
                        early.ReadChanges(points, true, ref view) > 0 && early.ReadChanges(points, true, ref view) < 0,
                        "An unchanged speed graph stays still during verification and redraws for the whole transfer");
                    int filled = early.Read(points);
                    Check(filled > 0 && points[0] == 0 && Enumerable.Range(0, filled).All(i => points[2 * i + 1] > 0.8f && points[2 * i + 1] <= 1) &&
                        early.Top >= early.Peak && early.TopText.EndsWith(" MB/s", StringComparison.Ordinal),
                        "Two seconds into a copy its speed graph is filled from edge to edge, under a round speed at or above the highest it shows");
                    shown.FilePanel.Show(rows, early, false);
                    await Picture(shown, "graph-early");
                    var late = new TransferSpeed();
                    for (int k = 1; k <= 640; k++)
                    {
                        double t = k * 0.15;
                        late.Add(t, 1e6 * (95 + 3 * Math.Sin(t / 3) - (t > 62 && t < 74 ? 38 : 0)));
                    }
                    shown.FilePanel.Show(rows, late, false);
                    await Picture(shown, "graph-late");
                    shown.FilePanel.Show(rows, speed, false);
                    files.Pick(3);
                    Check(!files.Skip.IsEnabled && !files.SkipPicked() && files.State(3) == Words.Get("Done"), "A file already copied cannot be skipped");
                    files.Unpick();
                    Core.Copy.CopyRun.WorkingForTests(plan, copying, busy, following);
                    shown.ShowCurrent(into);
                    Check(files.Current == 15 && rows.Describe(15, out string named, out _, out _) &&
                        shown.Origin.Text == named + "  →  " + into, "The heading stays with the same active file as the list when a second worker starts");
                    // The worker finished between painting the button and handling the click.
                    var priorPart = plan.Parts[plan.PartOf[busy.Item1]];
                    priorPart.Result[(int)busy.Item2] = Core.Copy.CopyPlan.Copied;
                    Core.Copy.CopyRun.WorkingForTests(plan, copying, following);
                    Check(files.Current == 15 && !files.SkipPicked() && files.State(16) != Words.Get("Skipped"),
                        "When the displayed file has finished, Skip this file never skips the worker's next file");
                    shown.ShowCurrent(into);
                    Check(files.Current == 16 && rows.Describe(16, out string now, out _, out _) && shown.Origin.Text == now + "  →  " + into,
                        "The next update moves the heading and the active row to the next file together");
                    priorPart.Result[(int)busy.Item2] = 0;
                    Core.Copy.CopyRun.WorkingForTests(plan, copying, busy);
                    files.Refresh();
                    Check(files.Skip.IsEnabled && files.SkipPicked() && files.State(15) == Words.Get("Skipped"),
                        "With no file picked, Skip this file skips the one being copied");
                    files.Running = false;
                    files.Enable();
                    Check(!files.Skip.IsEnabled && !files.SkipPicked(), "Nothing is skipped once the transfer is stopping");
                    shown.ToggleFiles(null, null);
                    await shown.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Check(!files.IsVisible && Math.Abs(shown.ActualHeight - small) < 1 && shown.FilesWord.Text == Words.Get("Show activity"),
                        "Hide activity puts it away and the window back to its size");
                    next = Open(trip, false);
                    Settings.Current.WaitForSave();
                    Check(!Settings.Current.PasteShowFiles && File.ReadAllText(saved).Contains("PasteShowFiles=False") && next.FilesWord.Text == Words.Get("Show activity"),
                        "Hide activity is kept for the next transfer too");
                    next.Close();
                    // Once it is done the files stay in view, nothing left to skip, under the graph of all of it.
                    shown.ToggleFiles(null, null);
                    shown.Ended("36 of 36 files done, 273 KB of 273 KB", string.Format(Words.Get("{0} on average"), "94.6 MB/s"),
                        "1 min 36 s", 1, well: true, trouble: false);
                    shown.Finish(Words.Get("Copy complete"), Words.Get("Every file was copied."));
                    shown.FilePanel.Show(rows, late, false);
                    shown.FilePanel.Finish();
                    await Picture(shown, "files-done");
                    Check(files.IsVisible && files.Done && !files.Skip.IsVisible && shown.FilesToggle.IsVisible && shown.Summary.IsVisible,
                        "A finished transfer keeps Show activity and its list, with nothing left to skip");
                    shown.ToggleFiles(null, null);
                    shown.Close();

                }

                // A transfer closes by itself only when its report has nothing to tell: a file skipped with Skip this file keeps it.
                Check(CopyStatus.Clean(new Core.Copy.CopyResult()) && !CopyStatus.Clean(new Core.Copy.CopyResult { TakenOff = 1 }) &&
                    !CopyStatus.Clean(new Core.Copy.CopyResult { Skipped = 1 }),
                    "A transfer with a file skipped, by its name or with Skip this file, keeps its report");

                // A paste of items another transfer is taking to the same folder adds no window: that one comes out of the
                // taskbar. With one more item only that one is left, and once it has ended the paste is an ordinary one.
                {
                    string from = Path.Combine(Path.GetTempPath(), "SpaceTide going", "from"), into = Path.Combine(Path.GetTempPath(), "SpaceTide going", "to");
                    string[] clips = { Path.Combine(from, "clip.mov"), Path.Combine(from, "photos") };
                    string extra = Path.Combine(from, "notes.txt");
                    var taking = new Window { Width = 240, Height = 120, ShowActivated = false, ShowInTaskbar = false, WindowState = WindowState.Minimized };
                    taking.Show();
                    try
                    {
                        bool added, more;
                        string[] rest, left;
                        using (Core.Copy.OnTheirWay.Publish(clips, into, new System.Windows.Interop.WindowInteropHelper(taking).Handle))
                        {
                            added = !Forwarded(clips, into, false, out rest);
                            more = Forwarded(clips.Append(extra).ToArray(), into, false, out left);
                        }
                        Check(!added && rest.Length == 0 && taking.WindowState == WindowState.Normal && !more && left.Length == 1 && left[0] == extra &&
                            !Forwarded(clips, into, false, out var again) && again == clips,
                            "A paste of items another transfer is taking to the same folder adds no window and brings that one forward; " +
                            "with one more item only that one is left; once that transfer has ended it is an ordinary paste");
                    }
                    finally { taking.Close(); }
                }

                string acceptedSequence = Environment.GetEnvironmentVariable(ShellIntegration.ReplaceGeneration);
                string verifySequence = Environment.GetEnvironmentVariable(ShellIntegration.VerifyGeneration);
                try
                {
                    Environment.SetEnvironmentVariable(ShellIntegration.ClipboardGeneration, "73");
                    Environment.SetEnvironmentVariable(ShellIntegration.VerifyGeneration, "73:on");
                    Check(ShellIntegration.VerifyPaste(false), "The paste can turn on verification just for this selection");
                    Check(ShellIntegration.VerifyPaste(false, move: true), "Cut and Paste can opt into verification for one move");
                    Environment.SetEnvironmentVariable(ShellIntegration.VerifyGeneration, "73:off");
                    Check(!ShellIntegration.VerifyPaste(true), "The paste can turn off verification just for this selection");
                    Check(ShellIntegration.VerifyPaste(true, move: true), "A paste cannot turn off required move verification");
                    Environment.SetEnvironmentVariable(ShellIntegration.VerifyGeneration, "72:off");
                    Check(ShellIntegration.VerifyPaste(true) && !ShellIntegration.VerifyPaste(false), "Stale choices use the verification setting");
                    Environment.SetEnvironmentVariable(ShellIntegration.VerifyGeneration, "72:on");
                    Check(!ShellIntegration.VerifyPaste(false, move: true), "A stale move choice does not change the saved setting");
                    Environment.SetEnvironmentVariable(ShellIntegration.ReplaceGeneration, null);
                    Check(!ShellIntegration.ReplaceApproved(true), "Legacy batch paste still asks before replacing");
                    Environment.SetEnvironmentVariable(ShellIntegration.ReplaceGeneration, "72");
                    Check(!ShellIntegration.ReplaceApproved(true), "A different selection cannot reuse replacement approval");
                    Environment.SetEnvironmentVariable(ShellIntegration.ReplaceGeneration, "73");
                    Check(!ShellIntegration.ReplaceApproved(false) && ShellIntegration.ReplaceApproved(true),
                        "Only explicit Paste and Replace can replace without another question");
                    foreach (bool cut in new[] { false, true })
                    {
                        string to = Directory.CreateDirectory(Path.Combine(work, cut ? "MoveReplace" : "CopyReplace")).FullName;
                        for (int i = 0; i < selection.Length; i++)
                        {
                            File.WriteAllText(selection[i], "incoming " + i);
                            string old = Path.Combine(to, Path.GetFileName(selection[i]));
                            File.WriteAllText(old, "existing");
                            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(i == 0 ? -2 : 2));
                        }
                        var replacement = FromClipboard(Files(selection, (byte)(cut ? 2 : 5), 0, 0, 0), to);
                        replacement.ConfigurePaste(applyToAll: true, ask: false, report: true);
                        Check(replacement._replaceApproved, "Replacement applies to this paste");
                        await replacement.Transfer();
                        Check(replacement._finished && !replacement._replaceApproved &&
                            selection.Select((path, i) => File.Exists(path) != cut &&
                                File.ReadAllText(Path.Combine(to, Path.GetFileName(path))) == "incoming " + i).All(ok => ok),
                            (cut ? "Move" : "Copy") + " replaces older and newer files for this paste only");
                        replacement.Close();
                    }
                }
                finally
                {
                    Environment.SetEnvironmentVariable(ShellIntegration.ClipboardGeneration, generation);
                    Environment.SetEnvironmentVariable(ShellIntegration.ReplaceGeneration, acceptedSequence);
                    Environment.SetEnvironmentVariable(ShellIntegration.VerifyGeneration, verifySequence);
                }

                string noSelection = Words.Get("Copy or cut files or folders in File Explorer first.");
                var error = new TransferWindow(noSelection);
                error.Show();
                Check(!error.ShowActivated && !error.IsActive && !error.IsKeyboardFocusWithin &&
                    error._finished && error.Summary.IsVisible && error.Report.Text == noSelection &&
                    !error.Choices.IsVisible && !error.Go.IsVisible && !error.Origin.IsVisible && error.Cancel.IsEnabled,
                    "An Explorer startup error shows the reason without taking focus or offering to transfer files");
                error.Close();

                var immediate = FromClipboard(Files(new[] { photo }), Directory.CreateDirectory(Path.Combine(work, "Immediate")).FullName);
                immediate.ConfigurePaste(applyToAll: true, ask: false, report: false);
                Check(!immediate.ShowActivated, "An automatic paste leaves keyboard focus with the current app");
                var closed = new TaskCompletionSource<bool>();
                immediate.Closed += (s, e) => closed.TrySetResult(true);
                immediate.ShowPaste();
                await Task.WhenAny(closed.Task, Task.Delay(5000));
                Check(closed.Task.IsCompleted && immediate._applyToAll && File.Exists(photo) &&
                    File.ReadAllText(Path.Combine(work, "Immediate", "notes.txt")) == "fixture data",
                    "Desktop Paste starts immediately and closes after success when requested");
                if (immediate.IsVisible) immediate.Close();

                var retained = FromClipboard(Files(new[] { photo }), Directory.CreateDirectory(Path.Combine(work, "Retained")).FullName);
                retained.ConfigurePaste(applyToAll: false, ask: false, report: true);
                retained.ShowPaste();
                for (int i = 0; i < 100 && !retained._finished; i++) await Task.Delay(50);
                await retained.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Check(retained.IsVisible && retained.Summary.IsVisible && !retained.Choices.IsVisible &&
                    File.ReadAllText(Path.Combine(work, "Retained", "notes.txt")) == "fixture data",
                    "Keep the report open shows a successful quick paste without a destination prompt");
                retained.Close();

                var rules = IgnoredPaths.Current;
                try
                {
                    IgnoredPaths.Current = new IgnoredPaths(new[] { target });
                    var blocked = FromClipboard(Files(new[] { source }), target);
                    blocked.ShowActivated = false;
                    blocked.Show();
                    await blocked.Transfer();
                    Check(!blocked._finished && blocked.Problem.Text == IgnoredPaths.Reason && !File.Exists(destination), "Paste honors exclusions");
                    blocked.Close();
                }
                finally { IgnoredPaths.Current = rules; }

                var copy = Open(source, false);
                copy.Verify.IsChecked = true;
                copy.Destination.Text = target;
                await copy.Transfer();
                Check(copy._finished && File.ReadAllText(destination) == File.ReadAllText(photo), "Verified folder copy");
                copy.Close();

                File.WriteAllText(photo, "new data");
                var clash = Open(source, false);
                clash.Verify.IsChecked = false;
                clash.Destination.Text = target;
                await clash.Transfer();
                Check(clash._finished && File.ReadAllText(destination) == "fixture data" && clash.Report.Text.Contains("already there"),
                    "Skip collisions and report them");
                clash.Close();

                string video = Path.Combine(work, "clip.bin");
                using (var stream = File.Create(video)) stream.SetLength((33 << 20) + 7);
                var fast = FromClipboard(Files(new[] { video }), target);
                fast.ShowActivated = false;
                fast.Show();
                fast.Verify.IsChecked = false;
                Check(!fast.FastCopy.IsVisible, "A copy finishes early by default, with no Fast copy to choose");
                await fast.Transfer();
                Check(fast._finished && new FileInfo(Path.Combine(target, "clip.bin")).Length == new FileInfo(video).Length &&
                    !fast.Report.Text.Contains(Words.Get("Some copies did not reach the drive")), "A copy that finished early is whole, and says nothing more");
                fast.Close();

                var movingFile = Open(photo, true);
                Check(movingFile.Verify.IsChecked == true && !movingFile.Verify.IsEnabled, "Move verification starts on and is controlled in Settings");
                movingFile.Destination.Text = target;
                await movingFile.Transfer();
                Check(movingFile._finished && !File.Exists(photo) && File.ReadAllText(Path.Combine(target, "notes.txt")) == "new data", "Move file");
                movingFile.Close();

                var canceled = Open(source, false);
                canceled.Destination.Text = Path.Combine(work, "Stopped");
                Task running = canceled.Transfer();
                canceled.Close();
                await running;
                Check(canceled._finished && canceled.Headline.Text == "Stopped" && !Directory.Exists(canceled.Destination.Text),
                    "Close cancels preflight without changing files");
                canceled.Close();

                var retry = Open(source, false);
                retry.Destination.Text = Path.Combine(source, "inside");
                await retry.Transfer();
                Check(!retry._finished && retry.Problem.IsVisible && retry.Choices.IsVisible, "Recursive target rejected with retry");
                retry.Close();
                File.AppendAllText(file, "TRANSFER TEST PASSED\n");
                code = 0;
            }
            catch (Exception ex) { File.AppendAllText(file, ex.ToString()); }
            finally
            {
                Registry.CurrentUser.DeleteSubKeyTree(key, false);
                if (Directory.Exists(work)) Directory.Delete(work, true);
                Application.Current.Shutdown(code);
            }
        }
    }
}
#endif
