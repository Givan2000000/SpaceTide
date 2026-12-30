using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Duplicates;

namespace Spacetide.UI
{
    // App: SpaceTide's own look (the one it shows now, of all its looks). System: Windows' light or dark.
    internal enum TransferTheme { App, System, Dark, Light }
    // App: as SpaceTide's own Progress bars. The other bars but Windows are those it offers there, by the same names.
    internal enum TransferBar { App, System, Automatic, Sweep, Blocks, Chomper, Still }

    // Both Explorer prompts must honor the same exclusions, language, units and undo policy.
    public sealed partial class Settings
    {
        public string DisplayLanguage = "";   // empty follows the Windows display language
        public string RegionalFormat = "";    // dates, times and numbers: empty follows Windows' regional format
        internal IgnoredPaths Exclusions = IgnoredPaths.Empty;
        public int DisplayUnit;
        public int DecimalPlaces = -1;
        public bool DecimalUnits;               // GB = 1000^3 instead of 1024^3
        internal CopyHistory.Limit UndoHistoryLimit, TransferHistoryLimit;
        // A new file needs no second click. Matching names still require an explicit choice.
        // PasteAsks brings back the question first, with the destination and the options to change.
        // Copy and cross-drive move verification are separate settings.
        // PasteReport ends every paste with its report window, also one that had nothing to tell.
        // PasteNameAtOnce gives a large pasted file its name without first waiting for the drive to say it is safe.
        // PasteReplaceOlder is for external file manager commands. Explorer replacement is a one-paste choice.
        // PasteShowFiles opens a transfer's window with its list of files, as Show files or Hide files left the last one.
        // PasteInWindow gives what is pasted or dropped in the app to that window too; off, the app copies it itself.
        public bool PasteAsks, PasteVerify, PasteReport, PasteNameAtOnce, PasteReplaceOlder, PasteShowFiles, PasteInWindow;
        internal TransferTheme PasteTheme;
        internal TransferBar PasteBar;
#if NATIVE_PASTE
        // What the app itself shows, as settings.ini (or the portable preferences) holds it: Settings.cs reads it there.
        string appTheme = "Dark";
        TransferBar appBar = TransferBar.Automatic;
        bool stillIcons, squareLook;
        uint[] darkLook, lightLook;
#endif

        // A window in SpaceTide's look has square corners where the app has them: in its classic layout, which the
        // Classic looks always use.
        internal bool TransferSquare => PasteTheme == TransferTheme.App &&
#if NATIVE_PASTE
            squareLook;
#else
            UseClassicLayout;
#endif

        // The bar of a transfer's window: Windows, Still, Sweep, Blocks or Chomper. Same as SpaceTide takes the app's
        // Progress bars choice, and Automatic, there and here, is a still bar while the task icons are still.
        internal TransferBar ShownBar
        {
            get
            {
#if NATIVE_PASTE
                var bar = PasteBar == TransferBar.App ? appBar : PasteBar;
                bool still = stillIcons;
#else
                var bar = PasteBar != TransferBar.App ? PasteBar : ProgressStyle switch
                {
                    BarMotion.Automatic => TransferBar.Automatic, BarMotion.Blocks or BarMotion.Segments => TransferBar.Blocks,
                    BarMotion.Chomper => TransferBar.Chomper, BarMotion.Still => TransferBar.Still, _ => TransferBar.Sweep
                };
                bool still = Animation == TaskAnimation.Still;
#endif
                return bar != TransferBar.Automatic ? bar : still ? TransferBar.Still : TransferBar.Sweep;
            }
        }

        // Called only when a window is needed. Quick pastes never read the Windows theme.
        internal bool DarkTransfer
        {
            get
            {
                if (PasteTheme == TransferTheme.Dark || PasteTheme == TransferTheme.Light) return PasteTheme == TransferTheme.Dark;
                if (PasteTheme == TransferTheme.App)
                {
#if NATIVE_PASTE
                    if (appTheme == "Dark" || appTheme == "ClassicDark") return true;
                    if (appTheme == "Light" || appTheme == "Classic") return false;
#else
                    if (Theme == ThemeMode.Dark || Theme == ThemeMode.ClassicDark) return true;
                    if (Theme == ThemeMode.Light || Theme == ThemeMode.Classic) return false;
#endif
                }
#if NATIVE_PASTE
                const uint dword = 0x10;
                uint size = sizeof(uint);
                return RegGetValueW((IntPtr)unchecked((int)0x80000001),
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme",
                    dword, IntPtr.Zero, out uint light, ref size) != 0 || light == 0;
#else
                return !UI.Theme.WindowsPrefersLight();
#endif
            }
        }

#if NATIVE_PASTE
        [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
        static extern int RegGetValueW(IntPtr root, string key, string name, uint flags, IntPtr type, out uint value, ref uint size);
#endif
        // Off, as since 1.5: a new copy to a drive inside the PC finishes once Windows holds it, as File Explorer's do,
        // and WriteCheck sends it to the drive after.  On: each copy waits for the drive, as all did before.
        public bool CopyWaitForDrive;
        public bool VerifyMoves = true;
        public bool KeepMoveUndo = true;
        public bool SkipMoveFlush;
#if !NATIVE_PASTE
        // Only the desktop app asks about turning these checks off.
        internal const string MoveFlushWarning = "SpaceTide may delete originals before the destination drive confirms the write. A crash, power loss or delayed write error could leave you with no usable copy. Only use this if you have a backup. This affects future moves in SpaceTide and File Explorer until you turn it off or enable move verification.";
        internal const string MoveVerificationWarning = "SpaceTide will still wait for writes to finish, but it may delete the original even if the destination contains corrupted data. You could lose the only good copy. This affects future moves between drives in SpaceTide and File Explorer until you turn verification back on.";
#endif
        internal const string BackgroundWriteWarning = "Windows may still be writing after SpaceTide finishes. A crash or power loss could corrupt the new copy.";
        internal const int ParallelTransfers = -1;
        // Auto (0), the default, queues transfers that share a physical drive. Parallel (-1) starts each at once.
        // A positive number caps whole transfers.
        internal int PasteJobs;
        public int CopyThreads; // 0 chooses a limit for the drives and selection.
        internal HashChoice HashAlgorithm;

        internal static HashChoice ReadHashAlgorithm(Dictionary<string, string> map) =>
            map.TryGetValue("HashAlgorithm", out var hash) ? hash switch
            {
                "XXH64" => HashChoice.XXH64, "XXH3" => HashChoice.XXH3, "ChainHash" => HashChoice.ChainHash,
                _ => HashChoice.Auto
            } : HashChoice.Auto;

        // Flow and Solid, the bars of earlier versions, and a bar or theme this version does not know are Same as SpaceTide.
        // (So is "Windows": the first versions wrote it for everybody who had chosen nothing. Its own bar is System now.)
        internal void ReadTransferAppearance(Dictionary<string, string> map)
        {
            map.TryGetValue("PasteBar", out string bar);
            PasteBar = BarNamed(bar, TransferBar.App);
            map.TryGetValue("PasteTheme", out string theme);
            PasteTheme = theme == "Light" ? TransferTheme.Light : theme == "Dark" ? TransferTheme.Dark :
                theme == "System" ? TransferTheme.System : TransferTheme.App;
#if NATIVE_PASTE
            appTheme = Bool(map, "ThemeChosen", false) && map.TryGetValue("Theme", out string mode) ? mode : "Dark";
            map.TryGetValue("ProgressStyle", out string style);   // (as ShownBar has it in the app)
            appBar = style == "Segments" ? TransferBar.Blocks : style is "Tide" or "Comet" or "Line" ? TransferBar.Sweep : BarNamed(style, TransferBar.Automatic);
            stillIcons = map.TryGetValue("TaskAnimation", out string icons) && icons == "Still";
            squareLook = appTheme == "Classic" || appTheme == "ClassicDark" || Bool(map, "ClassicLayout", false);
            // (read as words: only a window in SpaceTide's look needs the colours, and only one of them)
            map.TryGetValue("PasteLookDark", out darkText);
            map.TryGetValue("PasteLookLight", out lightText);
            darkLook = lightLook = null;
#endif
        }

        static TransferBar BarNamed(string name, TransferBar otherwise) => name switch
        {
            "System" => TransferBar.System, "Automatic" => TransferBar.Automatic, "Sweep" => TransferBar.Sweep,
            "Blocks" => TransferBar.Blocks, "Chomper" => TransferBar.Chomper, "Still" => TransferBar.Still, _ => otherwise
        };

        // How much a look says to a transfer's windows (PasteWindow.cpp: LookPart). One saved by an earlier version says
        // less (31, 25 or 24 parts), and the window works out the rest.
        internal const int LookParts = 32;

        // SpaceTide's own look for a transfer's windows when they show it, as 0xRRGGBB colours in the order of
        // PasteWindow.cpp's LookPart. Null: the window's own dark or light look.
        internal uint[] TransferLook(bool dark)
        {
            if (PasteTheme != TransferTheme.App) return null;
#if NATIVE_PASTE
            return dark ? darkLook ??= LookRead(darkText) : lightLook ??= LookRead(lightText);
#else
            return AppLook(dark);
#endif
        }

        // A colour of TransferLook as GDI takes it: 0xBBGGRR.
        internal static uint GdiColor(uint rgb) => ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | (rgb >> 16);

#if NATIVE_PASTE
        string darkText, lightText;

        static uint[] LookRead(string text)
        {
            string[] parts = text?.Split(',');
            if (parts == null || parts.Length != LookParts && parts.Length != 31 && parts.Length != 25 && parts.Length != 24) return null;
            var look = new uint[parts.Length];
            for (int i = 0; i < look.Length; i++)
                if (parts[i].Length != 6 || !uint.TryParse(parts[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out look[i]))
                    return null;
            return look;
        }
#else
        // The look the app shows while it is dark, or light: one of those chosen in Settings, or Classic.
        internal uint[] AppLook(bool dark)
        {
            var p = UI.Theme.WithOwn(dark ? Theme == ThemeMode.ClassicDark ? UI.Theme.ClassicDark : UI.Theme.Find(false, DarkTheme)
                : Theme == ThemeMode.Classic ? UI.Theme.Classic : UI.Theme.Find(true, LightTheme), this);
            // (a button as Theme.PlateOf makes it: a flat plate, with an edge only in the looks that draw one)
            bool framed = p.Shape == ButtonShape.Frame, classic = Theme == (dark ? ThemeMode.ClassicDark : ThemeMode.Classic);
            uint back = framed ? p.Bar : p.Edged || classic ? p.Raised : UI.Theme.PlateOn(p, p.Bar);
            uint[] look = { p.Bg, p.Panel, p.Card, p.CardHover, p.Elevated, p.Border, p.Line, p.Text, p.Text2, p.Muted, p.Accent,
                p.AccentHover, p.PrimaryA, p.PrimaryB, p.PrimaryInk, p.ButtonFill, p.ButtonInk, back,
                classic ? p.Border : !p.Edged ? back : framed || p.Light ? p.ButtonLine : p.Border, p.FieldLine, p.Track, p.Warning,
                p.Danger, p.DangerText, p.Success, p.Selection, p.OnPick, p.OnPickSoft, p.Bar, p.Well,
                (uint)p.Shape << 8 | (uint)Math.Round(p.Corner), p.SectionLine };
            for (int i = 0; i < look.Length; i++) look[i] &= 0xFFFFFF;
            return look;
        }

        /// <summary>The first start of a version whose looks have other colours than the last one's: the paste window gets
        /// them too.  (Nobody changed them here, so a save alone would leave what the file has.)</summary>
        internal void RenewPasteLooks()
        {
            WaitForSave();
            if (_baseline == null || _seenOnDisk == null || _seenOnDisk.Count == 0) return;
            if (_baseline.RemoveAll(entry => entry.Key.StartsWith("PasteLook", StringComparison.Ordinal) &&
                !(_seenOnDisk.TryGetValue(entry.Key, out string saved) && saved == entry.Value)) > 0) Save();
        }

        // Saved for the paste helper, which has no WPF to work the colours out: settings.ini's PasteLookDark and PasteLookLight.
        internal string AppLookText(bool dark) =>
            string.Join(",", Array.ConvertAll(AppLook(dark), c => c.ToString("X6", CultureInfo.InvariantCulture)));
#endif

        internal static int ReadPasteJobs(Dictionary<string, string> map)
        {
            int n = Int(map, "PasteJobs", 0);
            return n == ParallelTransfers || n == 1 || n == 2 || n == 4 ? n : 0;
        }

        internal static int ReadCopyThreads(Dictionary<string, string> map)
        {
            int n = Int(map, "CopyThreads", 0);
            return n == 1 || n == 2 || n == 4 || n == 8 || n == 16 || n == 24 || n == 32 ? n : 0;
        }

        static string FilePath => Path.Combine(App.DataDir, "settings.ini");
        static string TransferPath => Path.Combine(Elevation.SettingsFolder ?? App.DataDir, "settings.ini");

        internal static IgnoredPaths ReadExclusions() => ReadExclusions(OnDisk(TransferPath));

        static IgnoredPaths ReadExclusions(Dictionary<string, string> map) =>
            map != null && map.TryGetValue("IgnoredPaths", out var paths) ? new IgnoredPaths(ScanSet.Parts(paths)) : IgnoredPaths.Empty;

        // The Explorer listener can outlive several changes of transfer preferences.
        internal static void LoadForTransfer()
        {
            if (!Disabled) Current.ReadTransferOptions(TransferSettingsFile.ForTransfer(TransferPath, AppData.PortablePreferences));
            Current.ApplyTransferOptions();
        }

        internal void ReadTransferOptions(Dictionary<string, string> map)
        {
            if (map.TryGetValue("DisplayLanguage", out var language)) DisplayLanguage = Words.Preference(language);
            RegionalFormat = map.TryGetValue("RegionalFormat", out var region) ? Region.Preference(region) : "";
            Exclusions = ReadExclusions(map);
#if !NATIVE_PASTE
            // a theme the user picked; what versions before this one saved by themselves (Follow Windows) becomes dark
            ThemeChosen = Bool(map, "ThemeChosen", false);
            if (ThemeChosen) Theme = Choice(map, "Theme", Theme);
            DarkTheme = map.TryGetValue("DarkTheme", out var dark) ? dark : "";
            LightTheme = map.TryGetValue("LightTheme", out var lightLook) ? lightLook : "";
            Icons = Choice(map, "IconTheme", IconTheme.SpaceTide);
            ClassicLayout = Bool(map, "ClassicLayout", false);
            // (the bar of a transfer's window can be the app's own: TransferWindow takes it from these)
            ProgressStyle = Choice(map, "ProgressStyle", BarMotion.Automatic);
            Animation = Choice(map, "TaskAnimation", TaskAnimation.Spinner);
#endif
            DecimalUnits = Bool(map, "DecimalUnits", false);
            DisplayUnit = Math.Max(0, Math.Min(6, Int(map, "DisplayUnit", 0)));
            DecimalPlaces = Math.Max(-1, Math.Min(3, Int(map, "DecimalPlaces", -1)));
            UndoHistoryLimit = ReadUndoLimit(map);
            TransferHistoryLimit = ReadTransferLimit(map);
            PasteJobs = ReadPasteJobs(map);
            CopyThreads = ReadCopyThreads(map);
            HashAlgorithm = ReadHashAlgorithm(map);
            CopyWaitForDrive = Bool(map, "CopyWaitForDrive", false);
            ReadTransferAppearance(map);
            PasteAsks = Bool(map, "PasteAsks", false);
            PasteVerify = Bool(map, "PasteVerify", false);
            VerifyMoves = Bool(map, "VerifyMoves", true);
            KeepMoveUndo = Bool(map, "KeepMoveUndo", true);
            SkipMoveFlush = !VerifyMoves && Bool(map, "SkipMoveFlush", false);
            PasteReport = Bool(map, "PasteReport", false);
            PasteNameAtOnce = Bool(map, "PasteNameAtOnce", false);
            PasteReplaceOlder = Bool(map, "PasteReplaceOlder", false);
            PasteShowFiles = Bool(map, "PasteShowFiles", false);
            PasteInWindow = Bool(map, "PasteInWindow", false);
        }

        internal static CopyHistory.Limit ReadUndoLimit(Dictionary<string, string> map) =>
            map != null && map.TryGetValue("UndoHistoryLimit", out string text) ? ReadLimit(text) : default;

        internal static CopyHistory.Limit ReadTransferLimit(Dictionary<string, string> map)
        {
            if (map == null) return default;
            // Older versions used a single run limit. An explicit zero now
            // keeps all transfers, independently of the Undo setting.
            if (map.TryGetValue("TransferHistoryLimit", out string text)) return ReadLimit(text);
            var shared = ReadUndoLimit(map);
            return shared.BySize ? default : shared;
        }

        internal static string AsText(CopyHistory.Limit limit) => limit.Value.ToString(CultureInfo.InvariantCulture) + (limit.BySize ? " MiB" : "");

        // What is no limit removes nothing.
        static CopyHistory.Limit ReadLimit(string text)
        {
            bool bySize = text.EndsWith(" MiB", StringComparison.Ordinal);
            if (bySize) text = text.Substring(0, text.Length - 4);
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                ? new CopyHistory.Limit(value, bySize) : default;
        }

        // Only an explicit limit permits trimming. Check the saved value again
        // before replacing the log in case another window changed it.
        static CopyHistory.Limit SavedTransferLimit() => ReadTransferLimit(OnDisk(FilePath));

        void ApplyTransferOptions()
        {
            IgnoredPaths.Current = Exclusions;
            Format.DecimalUnits = DecimalUnits;
            Format.DisplayUnit = DisplayUnit;
            ContentHash.Preference = HashAlgorithm;
            Format.DecimalPlaces = DecimalPlaces;
#if !NATIVE_PASTE
            UI.Theme.DarkName = DarkTheme;      // which colours: put in place by Theme.Apply, which whoever changes them calls
            UI.Theme.LightName = LightTheme;
#endif
            Core.Organize.OrganizeRun.HistoryLimit = Disabled ? default : UndoHistoryLimit;
            CopyHistory.ReadLimit = Disabled || TransferHistoryLimit.Value == 0 ? null : SavedTransferLimit;
        }

#if !NATIVE_PASTE
        /// <summary>The check boxes of File Explorer's copy window are settings too. What was chosen there while the app was open
        /// is taken from the file: true when that changed something. A choice made here meanwhile stays.</summary>
        internal async System.Threading.Tasks.Task<bool> TakePasteChoices()
        {
            if (Disabled || AppData.WritesHeld) return false;
            lock (_saving) if (_writer != null) return false;   // (what is being saved is newer)
            int was = Revision;
            var map = await System.Threading.Tasks.Task.Run(OnDisk);
            return map != null && was == Revision && TakePasteChoices(map);
        }

        internal bool TakePasteChoices(Dictionary<string, string> map)
        {
            bool verify = Bool(map, "PasteVerify", PasteVerify), report = Bool(map, "PasteReport", PasteReport);
            if (verify == PasteVerify && report == PasteReport) return false;
            (PasteVerify, PasteReport) = (verify, report);
            // (a later choice here is a change from what the file holds now, also when it is the one before)
            _baseline = _baseline?.Select(kv => kv.Key switch
            {
                "PasteVerify" => new KeyValuePair<string, string>(kv.Key, verify.ToString()),
                "PasteReport" => new KeyValuePair<string, string>(kv.Key, report.ToString()),
                _ => kv,
            }).ToList();
            System.Threading.Interlocked.Increment(ref _revision);
            return true;
        }

        // The desktop uses its current values for history retention when the file is busy.
        static Dictionary<string, string> OnDisk()
        {
            try { return OnDisk(FilePath); }
            catch { return null; }
        }
#endif

        internal static Dictionary<string, string> OnDisk(string path) => TransferSettingsFile.Read(path);

        // A paste can change its report option while a desktop window is saving. Protect the read and
        // replacement together, only for settings writes, across both programs.
        internal static void WriteLocked(Action write)
        {
            string name = @"Global\Spacetide.Settings." + CopyHistory.PathHash(FilePath).ToString("x16", CultureInfo.InvariantCulture);
            using var writer = Elevation.SharedLock(true, name, out bool owned);
            if (!owned)
            {
                try { if (!writer.WaitOne(2000)) throw new IOException("settings.ini"); }
                catch (AbandonedMutexException) { }   // the waiting thread owns it now
            }
            try
            {
                if (AppData.WritesHeld) throw new IOException("settings.ini");
                write();
            }
            finally { writer.ReleaseMutex(); }
        }

#if NATIVE_PASTE
        /// <summary>
        /// One paste option as the paste window's check box sets it.  The file another SpaceTide may also save is read
        /// again just before, only that line changes, and the new file takes the old one's place in one step.
        /// </summary>
        internal static bool SaveTransferOption(string key, bool value)
        {
            if (Disabled || AppData.WritesHeld) return false;
            try { WriteLocked(Write); return true; }
            catch { return false; }

            void Write()
            {
                var lines = new List<string>();
                if (File.Exists(FilePath)) lines.AddRange(File.ReadAllLines(FilePath));
                string line = key + "=" + (value ? "True" : "False");
                int at = lines.FindIndex(l => l.IndexOf('=') is int eq && eq > 0 && string.Equals(l.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase));
                if (at >= 0) lines[at] = line;
                else lines.Add(line);
                Directory.CreateDirectory(App.DataDir);
                string tmp = FilePath + ".paste.tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = new System.Text.UTF8Encoding(false).GetBytes(string.Join("\r\n", lines) + "\r\n");
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                File.Move(tmp, FilePath, overwrite: true);
            }
        }
#endif

        static bool Bool(Dictionary<string, string> m, string k, bool def) => m.TryGetValue(k, out var v) && bool.TryParse(v, out bool b) ? b : def;

        static int Int(Dictionary<string, string> m, string k, int def) =>
            m.TryGetValue(k, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : def;
    }

    // The listener can read a language preference without initializing the desktop settings and WPF.
    internal static class TransferSettingsFile
    {
        internal const string PreferenceFormat = "SpaceTidePreferences";

        internal static Dictionary<string, string> ReadPreferences(string path, bool legacy = false)
        {
            var info = new FileInfo(path);
            if (!info.Exists && !legacy && !Directory.Exists(path)) return null;
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > 8 * 1024 * 1024)
                throw new InvalidDataException();
            var input = Read(path) ?? throw new InvalidDataException();
            if (!input.TryGetValue(PreferenceFormat, out string format) && legacy) return input;
            if (format != "1" || !input.ContainsKey("Theme") || !input.ContainsKey("Chart") ||
                !input.ContainsKey("DisplayLanguage") || !input.ContainsKey("Simple")) throw new InvalidDataException();
            return input;
        }

        // The native helper only needs presentation options. Never take transfer policy, exclusions,
        // verification or consent from the portable file. Failure to read local safety options still stops Paste.
        internal static Dictionary<string, string> ForTransfer(string file, string portable)
        {
            var values = Read(file) ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (portable == null) return values;
            try
            {
                var display = ReadPreferences(portable);
                if (display != null)
                    foreach (string key in new[] { "DisplayLanguage", "RegionalFormat", "Theme", "ThemeChosen", "DarkTheme", "LightTheme",
                        "IconTheme", "ClassicLayout", "DecimalUnits", "DisplayUnit", "DecimalPlaces", "PasteTheme", "PasteBar",
                        "ProgressStyle", "TaskAnimation", "PasteLookDark", "PasteLookLight" })
                    {
                        if (display.TryGetValue(key, out string value)) values[key] = value;
                        else values.Remove(key);
                    }
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException) { }
            return values;
        }

        // No settings yet is normal. A file we cannot read may contain exclusions or a request
        // to verify the copy. Do not start with defaults in that case. Open once and allow the
        // desktop to replace this version while we read it, never to edit it under the reader.
        internal static Dictionary<string, string> Read(string path)
        {
            for (int attempt = 1; ; attempt++)
            {
                using var file = Native.CreateFileW(path, Native.GENERIC_READ, Native.FILE_SHARE_READ | Native.FILE_SHARE_DELETE,
                    IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero);
                if (file.IsInvalid)
                {
                    int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                    if (error == 2 || error == 3) return null;    // file or folder not found
                    if (attempt < 3 && (error == 32 || error == 33))
                    {
                        System.Threading.Thread.Sleep(150);
                        continue;
                    }
                    throw new IOException("settings.ini: " + new System.ComponentModel.Win32Exception(error).Message);
                }
                using var stream = new FileStream(file, FileAccess.Read);
                using var reader = new StreamReader(stream, new System.Text.UTF8Encoding(false, true));
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (string line; (line = reader.ReadLine()) != null;)
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                return map;
            }
        }
    }
}
