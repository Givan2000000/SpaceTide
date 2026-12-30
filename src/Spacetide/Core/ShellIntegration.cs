using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Spacetide.Core
{
    /// <summary>
    /// Explorer commands under the user's own HKCU\Software\Classes.
    /// The Explore shortcut and the opt-in paste chooser have separate switches.
    /// </summary>
    public static class ShellIntegration
    {
        const string Classes = @"Software\Classes\";
        // Refresh once, after the registry handles close, even if a later write failed.
        // Start delivery immediately without waiting on other applications' UI threads.
        [DllImport("shell32.dll", ExactSpelling = true)]
        static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

        internal sealed class MenuRefresh : IDisposable
        {
            readonly Action notify;
            bool changed;

            internal MenuRefresh(Action notify = null) => this.notify = notify ?? RefreshExplorer;
            internal void Mark() => changed = true;
            public void Dispose()
            {
                if (changed) notify();
            }

            static void RefreshExplorer()
            {
                const int SHCNE_ASSOCCHANGED = 0x08000000;
                const uint SHCNF_IDLIST = 0, SHCNF_FLUSHNOWAIT = 0x2000;
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST | SHCNF_FLUSHNOWAIT, IntPtr.Zero, IntPtr.Zero);
            }
        }

        static bool Portable => File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, AppData.PortableMarker));

        // Removing an entry also removes the keys it alone kept, such as an emptied "shell" or "shellex", up to the
        // root it was written under. A key that holds anything else, or that another program fills meanwhile, stays.
        internal static void Prune(RegistryKey parent, string root, string key)
        {
            try
            {
                for (int cut = key.LastIndexOf('\\'); cut > 0; cut = key.LastIndexOf('\\'))
                {
                    key = key.Substring(0, cut);
                    using (var left = parent.OpenSubKey(root + key))
                        if (left == null || left.ValueCount != 0 || left.SubKeyCount != 0) return;
                    parent.DeleteSubKey(root + key, false);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is System.Security.SecurityException || ex is InvalidOperationException) { }
        }

        /// <summary>Setup turns the scan commands on with it, for the user who started it.</summary>
        internal const string EnableSwitch = "--enable-explorer-menu";
        internal static int EnableFromSetup() =>
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SPACETIDE_DATA")) && SetEnabled(true) == null ? 0 : 1;

        // The Recycle Bin verb can only open a review. It takes no paths or answers from Explorer.
        internal const string BinArg = "--review-recycle-bin";
        internal static bool ReviewBin(string[] args)
        {
#if HOSTED_DESKTOP || TESTS
            return args.Length == 1 && args[0] == BinArg;
#else
            return false;
#endif
        }

        const string ScanLabel = "SpaceTide…";
        internal const string FileArg = "--explorer-file";
        const string FileKey = @"*\shell\Spacetide";
        static readonly (string Key, string Path)[] Scans =
        {
            (@"Directory\shell\Spacetide", @"%1\."),
            (@"Drive\shell\Spacetide", @"%1\."),
            (@"Directory\Background\shell\Spacetide", @"%V\."),
            (FileKey, "%1")
        };

        // Recognize the previous preview's single-item and batch commands for migration
        // and removal. No copy or paste verbs are installed.
        internal const string CopyArg = "--explorer-copy", MoveArg = "--explorer-move", PasteArg = "--explorer-paste", BatchPasteArg = "--explorer-paste-all";
        static readonly (string Key, string Label, string Arg, string Path)[] Transfers =
        {
            (@"AllFilesystemObjects\shell\SpaceTide.Copy", "Copy", CopyArg, "%1"),
            (@"AllFilesystemObjects\shell\SpaceTide.Move", "Move", MoveArg, "%1"),
            // The final dot keeps the slash of a drive root from escaping the closing quote.
            (@"Directory\shell\SpaceTide.Paste", "Paste", PasteArg, @"%1\."),
            (@"Drive\shell\SpaceTide.Paste", "Paste", PasteArg, @"%1\."),
            (@"Directory\Background\shell\SpaceTide.Paste", "Paste", PasteArg, @"%V\."),
            (@"Directory\shell\SpaceTide.PasteAll", "Paste and replace", BatchPasteArg, @"%1\."),
            (@"Drive\shell\SpaceTide.PasteAll", "Paste and replace", BatchPasteArg, @"%1\."),
            (@"Directory\Background\shell\SpaceTide.PasteAll", "Paste and replace", BatchPasteArg, @"%V\.")
        };

        internal static bool IsBatchPaste(string arg) => string.Equals(arg, BatchPasteArg, StringComparison.OrdinalIgnoreCase);
        internal static bool IsPaste(string arg) => string.Equals(arg, PasteArg, StringComparison.OrdinalIgnoreCase) || IsBatchPaste(arg);

        internal static string TransferPath(string input, bool destination = false)
        {
            if (!AbsolutePath(input)) return null;
            try
            {
                string path = Path.GetFullPath(input);
                string root = Path.GetPathRoot(path);
                path = path.TrimEnd('\\');
                if (path.Length > root.TrimEnd('\\').Length) return path;
                return destination ? root : null;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is NotSupportedException) { return null; }
        }

        internal static bool TransferRequest(string[] args, out bool move, out string source)
        {
            source = null;
            move = args.Length > 0 && args[0].Equals(MoveArg, StringComparison.OrdinalIgnoreCase);
            bool paste = args.Length > 0 && IsPaste(args[0]);
            if (!move && !paste && (args.Length == 0 || !args[0].Equals(CopyArg, StringComparison.OrdinalIgnoreCase))) return false;
            // Reject extra arguments, including any attempt to bypass the collision dialog.
            if (args.Length == 2) source = TransferPath(args[1], paste);
            return true;
        }

        internal static bool AbsolutePath(string path) =>
            !string.IsNullOrWhiteSpace(path) && path.IndexOf('"') < 0 && path.IndexOf('\0') < 0 &&
            ((path.Length >= 3 && path[1] == ':' && char.IsLetter(path[0]) && (path[2] == '\\' || path[2] == '/')) ||
             (path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith(@"\\.\", StringComparison.Ordinal) &&
              !path.StartsWith(@"\\?\", StringComparison.Ordinal) && path.IndexOf('\\', 2) > 2));

        internal static string PasteProgram(string exe)
        {
#if HOSTED_DESKTOP
            // The launcher handles Paste even if an upgrade left an older helper beside it.
            return exe;
#else
            if (!Environment.Is64BitOperatingSystem || OsVersion.Build < 19041) return exe;
            string helper = Path.Combine(Path.GetDirectoryName(exe), "SpaceTideHelper.exe");
            if (!File.Exists(helper)) return exe;
            // A portable folder or an upgrade can contain an older helper. It may not
            // support the registered commands or the current replacement safeguards.
            try
            {
                var info = FileVersionInfo.GetVersionInfo(helper);
                if (info.ProductName != "SpaceTide" || info.FileDescription != "SpaceTideHelper") return exe;
                var desktop = FileVersionInfo.GetVersionInfo(exe);
                return info.ProductVersion == desktop.ProductVersion && info.FileVersion == desktop.FileVersion ? helper : exe;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception)
            {
                // The helper may have been removed or locked during an update.
                return exe;
            }
#endif
        }

        static string TransferCommand(int i, string exe) =>
            "\"" + exe + "\" " + Transfers[i].Arg + " \"" + Transfers[i].Path + "\"";

        static bool ManagedElsewhere(RegistryKey verb, RegistryKey cmd)
        {
            using var target = verb.OpenSubKey("DropTarget");
            return target != null || cmd?.GetValue("DelegateExecute") != null || verb.GetValue("ExplorerCommandHandler") != null ||
                verb.GetValue("SubCommands") != null || verb.GetValue("ExtendedSubCommandsKey") != null;
        }

        static bool Hidden(RegistryKey verb) =>
            verb.GetValue("LegacyDisable") != null || verb.GetValue("ProgrammaticAccessOnly") != null ||
            verb.GetValue("Extended") != null || verb.GetValue("AppliesTo") != null;

        static bool Active(RegistryKey verb, string action)
        {
            using var cmd = verb.OpenSubKey("command");
            return string.Equals(cmd?.GetValue("") as string, action, StringComparison.OrdinalIgnoreCase) &&
                !ManagedElsewhere(verb, cmd) && !Hidden(verb) &&
                string.Equals(verb.GetValue("MultiSelectModel") as string, "Single", StringComparison.OrdinalIgnoreCase);
        }

        static void WriteVerb(RegistryKey parent, string path, string exe, string label, string action)
        {
            using var verb = parent.CreateSubKey(path);
            verb.DeleteValue("LegacyDisable", false);
            verb.DeleteValue("ProgrammaticAccessOnly", false);
            verb.DeleteValue("Extended", false);
            verb.SetValue("", label);
            verb.SetValue("Icon", "\"" + exe + "\",0");
            // A static verb receives one path. Never silently act on just the first item of a selection.
            verb.SetValue("MultiSelectModel", "Single");
            verb.SetValue("NeverDefault", "");
            verb.SetValue("NoWorkingDirectory", "");
            using var command = verb.CreateSubKey("command");
            command.SetValue("", action);
        }

        internal enum MenuState { Off, Partial, On, Unavailable }

        static bool IsTransfer(RegistryKey verb, int i, string exe)
        {
            bool Uses(string name) => Active(verb, TransferCommand(i, Path.Combine(Path.GetDirectoryName(exe), name)));
            return verb != null && verb.GetValue("") as string == Transfers[i].Label + " with SpaceTide…" &&
                (Active(verb, TransferCommand(i, exe)) || i >= 2 && (Uses("SpaceTideHelper.exe") || Uses("SpaceTide.Paste.exe")));
        }

        // Settings can explicitly remove the old static menu commands from a different
        // portable folder. Match the entire original registration without opening its exe.
        // A null refresh only checks whether to offer the button.
        internal static bool LegacyTransfers(RegistryKey parent, string root, MenuRefresh refresh = null)
        {
            bool found = false;
            for (int i = 0; i < Transfers.Length; i++)
            {
                string path = root + Transfers[i].Key;
                using var verb = parent.OpenSubKey(path);
                if (verb == null || verb.ValueCount != 5 || verb.SubKeyCount != 1 ||
                    verb.GetValue("NeverDefault") as string != "" || verb.GetValue("NoWorkingDirectory") as string != "" ||
                    !(verb.GetValue("Icon") is string icon) || !icon.StartsWith("\"", StringComparison.Ordinal) ||
                    !icon.EndsWith("\\SpaceTide.exe\",0", StringComparison.OrdinalIgnoreCase)) continue;
                string exe = icon.Substring(1, icon.Length - 4);
                if (!AbsolutePath(exe) || !IsTransfer(verb, i, exe)) continue;
                using var cmd = verb.OpenSubKey("command");
                if (cmd == null || cmd.ValueCount != 1 || cmd.SubKeyCount != 0) continue;
                if (refresh == null) return true;
                found = true;
                refresh.Mark();
                parent.DeleteSubKeyTree(path, false);
                Prune(parent, root, Transfers[i].Key);
            }
            return found;
        }

        internal static bool HasLegacyTransfers
        {
            get
            {
                try { return LegacyTransfers(Registry.CurrentUser, Classes); }
                catch { return false; }
            }
        }

        internal static string RemoveLegacyTransfers()
        {
            try
            {
                lock (Scans)
                {
                    using var refresh = new MenuRefresh();
                    LegacyTransfers(Registry.CurrentUser, Classes, refresh);
                }
                return null;
            }
            catch (Exception ex) { return "Could not change File Explorer’s menu. " + ex.Message; }
        }

        // Remove only intact preview verbs for this installation. A menu editor, a
        // delegated command or a second portable copy retains control of its entries.
        internal static void RetireTransfers(RegistryKey parent, string root, MenuRefresh refresh = null)
        {
            string exe = ExePath;
            bool pair = true;
            for (int i = 0; i < Transfers.Length; i++)
            {
                string path = root + Transfers[i].Key;
                using var verb = parent.OpenSubKey(path);
                if (!IsTransfer(verb, i, exe))
                {
                    if (i < 2) pair = false;
                    continue;
                }
                refresh?.Mark();
                parent.DeleteSubKeyTree(path, false);
                Prune(parent, root, Transfers[i].Key);
            }
            // Replace the two source shortcuts once. Never re-enable an entry the user subsequently removes.
            if (pair && InspectScans(parent, root) == MenuState.Off && CanEnableScans(parent, root))
                WriteScans(parent, root, ScanChange.Enable, refresh);
        }

        // Pin both the chooser and the short-lived transfer worker to the same clipboard generation.
        internal const string ClipboardGeneration = "SPACETIDE_PASTE_SEQUENCE";
        internal const string ReplaceGeneration = "SPACETIDE_REPLACE_SEQUENCE";

        internal const string VerifyGeneration = "SPACETIDE_VERIFY_SEQUENCE";
        internal const string PasteFrame = "SPACETIDE_PASTE_FRAME";
        const string PasteFolder = "SPACETIDE_PASTE_FOLDER";

        static readonly string[] Notes = { ClipboardGeneration, PasteFrame, ReplaceGeneration, VerifyGeneration, PasteFolder };
        const string NotesSwitch = "--paste-notes";

        /// <summary>What the program that pastes is told beside its order: the clipboard it is for, the window it was asked
        /// for in, and what was chosen there. Each stands in the environment under its name (<see cref="Notes"/>).</summary>
        /// <param name="folder">Which folder the destination was when the user was asked (CopyRun.FolderId).</param>
        internal static string[] PasteNotes(uint sequence, IntPtr owner, bool replace, bool? verify, string folder = "")
        {
            string id = sequence.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return new[]
            {
                id, id + ":" + owner.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture), replace ? id : "",
                verify.HasValue ? id + (verify.Value ? ":on" : ":off") : "", folder
            };
        }

        internal static void Tell(string[] notes, Action<string, string> set)
        {
            for (int i = 0; i < Notes.Length; i++) set(Notes[i], notes[i].Length == 0 ? null : notes[i]);
        }

        /// <summary>The same as arguments: Windows starts a program with administrator rights without this environment.</summary>
        internal static string AsArguments(string[] notes) => " " + NotesSwitch + " " + string.Join(",", notes);

        /// <summary>The other end of it: the arguments without them.</summary>
        internal static string[] TakeNotes(string[] args)
        {
            int at = Array.IndexOf(args, NotesSwitch);
            if (at < 2 || at + 1 >= args.Length || args[at + 1].Split(',') is not { } notes || notes.Length != Notes.Length) return args;
            Tell(notes, Environment.SetEnvironmentVariable);
            Elevation.TakeData(args);
            Elevation.TakeSettings(args);
            Array.Resize(ref args, at);
            return args;
        }

        // Only check when progress actually appears. The user may have switched
        // away from the Explorer window during the delay for short transfers.
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        internal static bool PasteInFront(IntPtr foreground)
        {
            if (foreground == IntPtr.Zero) return false;
            string sequence = Environment.GetEnvironmentVariable(ClipboardGeneration);
            return uint.TryParse(sequence, out uint id) && id != 0 &&
                Environment.GetEnvironmentVariable(PasteFrame) ==
                    sequence + ":" + foreground.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Which folder the destination was when the user was asked, or empty.</summary>
        internal static string PasteFolderId => Environment.GetEnvironmentVariable(PasteFolder) ?? "";

        /// <summary>The window the paste was asked for in.</summary>
        internal static IntPtr PasteWindow =>
            Environment.GetEnvironmentVariable(PasteFrame) is string frame && long.TryParse(frame.Substring(frame.IndexOf(':') + 1), out long window) ? new IntPtr(window) : IntPtr.Zero;

        internal static bool VerifyPaste(bool defaultValue, bool move = false)
        {
            // A paste can add protection to a move. Only Settings can disable it.
            if (move && defaultValue) return true;
            string sequence = Environment.GetEnvironmentVariable(ClipboardGeneration);
            if (!uint.TryParse(sequence, out uint id) || id == 0) return defaultValue;
            string choice = Environment.GetEnvironmentVariable(VerifyGeneration);
            return choice == sequence + ":on" || (defaultValue && choice != sequence + ":off");
        }

        // Older Paste All shortcuts only preselect "apply to all". Only a fresh,
        // explicit choice in this chooser can authorize replacing this selection.
        internal static bool ReplaceApproved(bool batch)
        {
            if (!batch) return false;
            string sequence = Environment.GetEnvironmentVariable(ClipboardGeneration);
            return uint.TryParse(sequence, out uint id) && id != 0 &&
                Environment.GetEnvironmentVariable(ReplaceGeneration) == sequence;
        }
        [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();

        internal static bool FromShortcut => Environment.GetEnvironmentVariable(ClipboardGeneration) != null;
        internal static bool ClipboardMatches()
        {
            string value = Environment.GetEnvironmentVariable(ClipboardGeneration);
            return value == null || uint.TryParse(value, out uint expected) && expected != 0 && expected == GetClipboardSequenceNumber();
        }

        internal static string ExePath
        {
            get { using var self = Process.GetCurrentProcess(); return self.MainModule?.FileName ?? ""; }
        }

        /// <summary>Quotes a path for a command line. A trailing backslash must be doubled ("C:\\") or it would escape the quote.</summary>
        internal static string QuoteArg(string path)
        {
            if (string.IsNullOrEmpty(path)) return "\"\"";
            int trailing = 0;
            for (int i = path.Length - 1; i >= 0 && path[i] == '\\'; i--) trailing++;
            return "\"" + path + new string('\\', trailing) + "\"";
        }

        static string ScanCommand(string exe, string pattern) =>
            "\"" + exe + "\" " + (pattern == "%1" ? FileArg : "--scan") + " \"" + pattern + "\"";
        static string LegacyCommand(string exe) => "\"" + exe + "\" \"%V\"";

        public static bool IsEnabled => ScanStatus == MenuState.On;

        internal static MenuState ScanStatus
        {
            get
            {
                try { return InspectScans(Registry.CurrentUser, Classes); }
                catch { return MenuState.Unavailable; }
            }
        }

        internal static MenuState InspectScans(RegistryKey parent, string root)
        {
            string exe = null;
            int found = 0;
            foreach (var (key, pattern) in Scans)
            {
                using var verb = parent.OpenSubKey(root + key);
                if (verb == null) continue;
                exe ??= ExePath;
                if (verb.GetValue("") as string != ScanLabel || !Active(verb, ScanCommand(exe, pattern)))
                    return MenuState.Partial;
                found++;
            }
            return found == 0 ? MenuState.Off : found == Scans.Length ? MenuState.On : MenuState.Partial;
        }

        public static string SetEnabled(bool on)
        {
            try
            {
                lock (Scans)
                {
                    if (on && !CanEnableScans(Registry.ClassesRoot, ""))
                        return "Another program controls some File Explorer commands. No commands were changed.";
                    using var refresh = new MenuRefresh();
                    WriteScans(Registry.CurrentUser, Classes, on ? ScanChange.Enable : ScanChange.Disable, refresh);
                    if (InspectScans(Registry.CurrentUser, Classes) != (on ? MenuState.On : MenuState.Off))
                        return "Some File Explorer commands are disabled or managed by another program.";
                }
                return null;
            }
            catch (Exception ex) { return "Could not change File Explorer’s menu. " + ex.Message; }
        }

        internal enum ScanChange { Enable, Disable, Repair }

        internal static bool CanEnableScans(RegistryKey parent, string root)
        {
            string exe = ExePath;
            foreach (var (key, pattern) in Scans)
            {
                using var verb = parent.OpenSubKey(root + key);
                if (verb != null && !MayChangeScan(verb, exe, pattern, ScanChange.Enable)) return false;
            }
            return true;
        }

        // Only an explicit opt-in may add a missing entry or restore one hidden by a menu editor.
        internal static void WriteScans(RegistryKey parent, string root, ScanChange change, MenuRefresh refresh = null)
        {
            string exe = null;
            bool upgrading = change == ScanChange.Repair;
            foreach (var (key, pattern) in Scans)
            {
                string path = root + key;
                using var verb = parent.OpenSubKey(path);
                if (upgrading && key != FileKey)
                {
                    if (verb == null || verb.GetValue("") as string != "Scan with SpaceTide" ||
                        !Active(verb, ScanCommand(exe ??= ExePath, pattern))) upgrading = false;
                }
                if (verb == null && change != ScanChange.Enable && !(upgrading && key == FileKey)) continue;
                exe ??= ExePath;
                if (verb != null && !MayChangeScan(verb, exe, pattern, change)) continue;
                refresh?.Mark();
                if (change == ScanChange.Disable)
                {
                    parent.DeleteSubKeyTree(path, false);
                    Prune(parent, root, key);
                }
                else WriteVerb(parent, path, exe, ScanLabel, ScanCommand(exe, pattern));
            }
        }

        static bool MayChangeScan(RegistryKey verb, string exe, string pattern, ScanChange change)
        {
            using var cmd = verb.OpenSubKey("command");
            if (ManagedElsewhere(verb, cmd) || change != ScanChange.Disable && verb.GetValue("AppliesTo") != null) return false;
            var current = cmd?.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            bool repair = change == ScanChange.Repair;
            if (current == null)
                return !repair && string.Equals(verb.GetValue("Icon") as string, "\"" + exe + "\",0", StringComparison.OrdinalIgnoreCase);
            if (!(current is string command)) return false;
            if (string.Equals(command, ScanCommand(exe, pattern), StringComparison.OrdinalIgnoreCase))
                return !repair || verb.GetValue("") as string == "Scan with SpaceTide" && Active(verb, command);
            if (repair && Hidden(verb)) return false;
            if (string.Equals(command, LegacyCommand(exe), StringComparison.OrdinalIgnoreCase)) return true;

            // At its start a copy never takes the shortcut away from another copy that is still there, and a portable
            // copy not even from one that is gone. Turned on or off in Settings, the person's own choice, any copy
            // replaces or removes SpaceTide's own entries, whichever copy of SpaceTide they open.
            return !(Portable && repair) && CopyIn(command) is string old &&
                verb.GetValue("Icon") as string == "\"" + old + "\",0" && (!repair || !File.Exists(old));
        }

        /// <summary>The program in a menu command that SpaceTide wrote, this version or an earlier one.  Null for any other command.</summary>
        static string CopyIn(string command)
        {
            if (command == null || !command.StartsWith("\"", StringComparison.Ordinal)) return null;
            int end = command.IndexOf('"', 1);
            if (end < 4) return null;
            string exe = command.Substring(1, end - 1), rest = command.Substring(end + 1);
            foreach (string arg in new[] { " --scan", " " + FileArg })
                if (rest.StartsWith(arg + " ", StringComparison.Ordinal)) rest = rest.Substring(arg.Length);
            return exe[1] == ':' && exe.EndsWith(@"\SpaceTide.exe", StringComparison.OrdinalIgnoreCase) &&
                rest is " \"%1\"" or " \"%V\"" or " \"%1\\.\"" or " \"%V\\.\"" ? exe : null;
        }

        /// <summary>The program of another copy of SpaceTide that commands of the menu still name.  Null when there is none.</summary>
        internal static string OtherScanCopy(RegistryKey parent, string root)
        {
            foreach (var (key, _) in Scans)
            {
                using var cmd = parent.OpenSubKey(root + key + @"\command");
                if (CopyIn(cmd?.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string) is string exe &&
                    !string.Equals(exe, ExePath, StringComparison.OrdinalIgnoreCase)) return exe;
            }
            return null;
        }

        internal static string OtherScan
        {
            get
            {
                try { return OtherScanCopy(Registry.CurrentUser, Classes); }
                catch { return null; }
            }
        }

        /// <summary>When the entries exist but point at an exe that moved, points them at this one.</summary>
        public static void RepairIfMoved()
        {
            try
            {
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SPACETIDE_DATA"))) return;
                using var refresh = new MenuRefresh();
                lock (Scans)
                {
                    WriteScans(Registry.CurrentUser, Classes, ScanChange.Repair, refresh);
                    RetireTransfers(Registry.CurrentUser, Classes, refresh);
                }
            }
            catch { }
        }

        /// <summary>
        /// The folder a menu entry passed.  Explorer passes a drive as "D:\" in quotes, which Windows' own rules
        /// read back as D:" - this turns that into D:\ again.
        /// </summary>
        public static string NormalizeArg(string arg)
        {
            if (string.IsNullOrEmpty(arg)) return arg;
            arg = arg.Trim().TrimEnd('"');
            if (arg.Length == 2 && arg[1] == ':') arg += "\\";
            return arg;
        }
    }
}
