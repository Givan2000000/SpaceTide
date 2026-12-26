#if TESTS
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;

namespace Spacetide;

internal static partial class App
{
    static string timing;
    static bool withoutFileList, noSpread;
    static int aheadMode;
    static bool waitWindow;
    static bool expectVerification, verifyAfter, verifyLater, holdWrites, chosenInWindow;
    static int writesHeld;
    static DateTime ready;
    static void MarkReady() => ready = DateTime.UtcNow;
    // What the engine says about the copy that was timed: how it went about it, how long the copying and the
    // finishing took, and what a file cost on its thread, step by step.
    static CopyResult timed;
    // --threads <n>, --large-at-once <n>, --direct-from <bytes> and --cached set the engine's own test options
    // for the timed paste, to compare ways on long copies. A paste people make leaves them as they are.
    static int tuneThreads, tuneLarge = -1, tuneChunk, tuneBuffers, tuneFirst, tuneSpread;
    static long tuneDirectFrom;
    static bool tuneCached, staggerFirst;
    static void Tune(CopyOptions options)
    {
        if (tuneThreads > 0) options.Threads = tuneThreads;
        if (tuneLarge >= 0) options.LargeAtOnce = tuneLarge;
        if (tuneDirectFrom > 0) options.DirectFrom = tuneDirectFrom;
        if (tuneCached) options.Cached = true;
        if (tuneChunk > 0) options.LargeChunk = tuneChunk;
        if (tuneBuffers > 0) options.LargeBuffers = tuneBuffers;
        options.NoSpread = noSpread;
        options.SpreadUpTo = tuneSpread;
        if (tuneFirst > 0) options.FirstChunk = tuneFirst;
        options.StaggerFirst = staggerFirst;
        options.TimeSteps = timing != null;
        // (--no-file-list: the run without what Skip this file needs, to time what that costs)
        if (withoutFileList) options.Items = null;
    }
    static long Number(string[] args, string name, long otherwise)
    {
        int at = Array.IndexOf(args, name);
        // Use the same numeric format on every PC. Initializing the user's locale
        // only in runs with numeric overrides would bias launch timings.
        return at >= 0 && at + 1 < args.Length &&
            long.TryParse(args[at + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : otherwise;
    }

    [DllImport("kernel32.dll")]
    static extern unsafe int K32GetProcessMemoryInfo(IntPtr process, nuint* counters, uint bytes);

    static void WritePipes()
    {
        if (CopyRun.PipeLog == null) return;
        var text = new StringBuilder();
        double ms = 1000.0 / Stopwatch.Frequency;
        void Note(string kind, CopyRun.Sample s) => text.Append(FormattableString.Invariant(
            $"    {kind}: {s.Calls} calls, {s.Total * ms:F3} ms total, longest {s.Peak * ms:F3} ms at byte {s.Offset}\n"));
        foreach (var p in CopyRun.PipeLog)
        {
            if (p.Size == 0) continue;
            text.Append(FormattableString.Invariant(
                $"  Native pipe: {p.Size} bytes, first {p.First}, then {p.Chunk}, {p.Slots} slots, source {p.ReadMode}\n"));
            Note("read", p.Times.Read);
            Note("reader waiting for a free buffer", p.Times.Full);
            Note("write", p.Times.Write);
            Note("writer waiting for data", p.Times.Empty);
        }
        if (text.Length != 0) File.AppendAllText(timing, text.ToString());
    }

    static unsafe void WriteTiming()
    {
        if (timing == null) return;
        var end = DateTime.UtcNow;
        using var self = Process.GetCurrentProcess();
        var launch = self.StartTime.ToUniversalTime();
        // PROCESS_MEMORY_COUNTERS on x64. Directly query this process without enumerating other processes.
        nuint* counters = stackalloc nuint[9];
        bool measured = K32GetProcessMemoryInfo(new IntPtr(-1), counters, 72) != 0;
        long working = measured ? (long)counters[1] : 0, commit = measured ? (long)counters[8] : 0;
        File.AppendAllText(timing, FormattableString.Invariant(
            $"{(ready - launch).TotalMilliseconds:F1} ms ready, {(end - ready).TotalMilliseconds:F1} ms after confirmation, C++ files {CopyRun.NativeFiles}, pipelines {CopyRun.NativeStreams}, peak working set {working}, peak commit {commit}\n"));
        if (timed != null)
            File.AppendAllText(timing, FormattableString.Invariant(
                $"  {timed.Files} files, {timed.Bytes} bytes, {timed.Workers} workers and {timed.LargeAtOnce} large at once, {timed.How}; copying {timed.Copying.TotalMilliseconds:F1} ms, finishing {timed.Finishing.TotalMilliseconds:F1} ms{(timed.Spent == null ? "" : "; " + timed.Spent)}\n"));
        WritePipes();
    }

    // Only the developer build can synthesize a selection, always inside a fresh benchmark tree.
    // These branches never read the clipboard, cut items, or change Explorer registration.
    static unsafe int Test(string[] args, out int flags)
    {
        flags = 0;
        if (args[0] == "--fixtures" || args[0] == "--test-share") Language();
        if (args[0] == "--fixtures" && (args.Length == 2 || (args.Length == 3 && args[2] == "--keep")))
        {
            var output = NewFolder(args[1]);
            bool passed = true;
            var log = new StringBuilder();
            try
            {
                using var workspace = new Cli.FixtureWorkspace(output, args.Length == 3);
                var root = workspace.Folder;
                void Check(bool ok, string label)
                {
                    log.AppendLine((ok ? "PASS " : "FAIL ") + label);
                    passed &= ok;
                }
                var keys = UI.Words.Read("en");
                Check(keys.ContainsKey("Copy") && keys.ContainsKey("Move") &&
                    keys.ContainsKey("Verify each copy before removing the original") &&
                    keys.ContainsKey("Verify all files after copying") && keys.ContainsKey("Verifying") &&
                    keys.ContainsKey("Copy complete") && keys.ContainsKey("whole folders") &&
                    keys.ContainsKey("Stopping…") && keys.ContainsKey("Apply to all remaining conflicts") &&
                    keys.ContainsKey("Show activity details") && keys.ContainsKey("Hide activity details"),
                    "Paste pack includes choices, counts, progress and results");
                const string share = @"\\server\share\";
                string deep = new string('x', 60) + @"\Archive";
                Check(DestinationLabel(@"D:\Photos") == @"D:\Photos" &&
                    DestinationLabel(@"D:\" + deep) == @"D:\…\Archive" &&
                    DestinationLabel(share + deep + @"\") == share + @"…\Archive",
                    "Compact paths preserve the drive or share and the destination folder");
                foreach (var choice in UI.Words.Languages)
                {
                    if (choice.Code == "en") continue;
                    var labels = UI.Words.Read(choice.Code);
                    Check(labels.Count == keys.Count && keys.Keys.All(labels.ContainsKey) &&
                        labels["Settings"] != "Settings" && labels["Display language"] != "Display language" &&
                        labels.Values.All(value => !string.IsNullOrWhiteSpace(value)), "read complete language pack for " + choice.Code);
                }
                // A supplementary character is two UTF-16 code units. Its case pair
                // must match both the excluded folder itself and files beneath it.
                string upper = Path.Combine(root, "skip-\U00010400");
                string lower = Path.Combine(root, "skip-\U00010428");
                var excluded = new IgnoredPaths(new[] { upper });
                Check(excluded.Hides(lower) && excluded.Hides(Path.Combine(lower, "child")) &&
                    !excluded.Hides(lower + "-other"), "Unicode folder exclusion across case and separator boundaries");
                Check(PasteScrollCheck() == 1, "Native text scrolls only on overflow and keeps system scrolling in High Contrast");
                string regions = RegionFixtures();
                Check(regions.Length == 0, "A region chosen in Settings has its dates, times and numbers as Windows writes them" + (regions.Length > 0 ? ": " + regions : ""));
                int files = PasteFilesCheck(1_000_000, &NumberedRow, "Waiting\tCopying\tDone\tFailed\tSkipped\tVerifying\tVerified\tName\tSize\tStatus\tSkip");
                Check(files == 1, "The list of a million files shows six rows, follows the file being copied until a row is picked, and skips a waiting file or the one being copied, never one done" +
                    (files < 0 ? $" (step {-files})" : ""));
                Check(PickedFixtures(), "File Explorer's list of picked items says which are folders, and a list it cannot vouch for says nothing");
                bool shownBefore = filesOn;
                filesOn = true;
                int opened = WindowOptions();
                filesOn = false;
                int closed = WindowOptions();
                filesOn = shownBefore;
                Check((opened & 256) != 0 && (closed & 256) == 0 && Clean(new CopyResult()) && !Clean(new CopyResult { TakenOff = 1 }),
                    "The window opens with its list of files as the last one was left, and a file skipped with Skip this file keeps the report");
                // Settings > Copy / Move: the bar reaches the window in its options, the app's look when it asks for colours.
                var keptBar = UI.Settings.Current.PasteBar;
                var bars = new[] { UI.TransferBar.System, UI.TransferBar.Still, UI.TransferBar.Sweep, UI.TransferBar.Blocks, UI.TransferBar.Chomper }
                    .Select(bar => { UI.Settings.Current.PasteBar = bar; return (WindowOptions() >> 9) & 7; }).ToArray();
                UI.Settings.Current.PasteBar = keptBar;
                var appearance = new UI.Settings();
                string colours = string.Join(",", Enumerable.Range(0, UI.Settings.LookParts).Select(i => (0x102030 + i).ToString("X6", CultureInfo.InvariantCulture)));
                var map = new System.Collections.Generic.Dictionary<string, string>
                {
                    ["PasteBar"] = "Flow", ["ProgressStyle"] = "Chomper", ["ThemeChosen"] = "True", ["Theme"] = "Light",
                    // (a look saved by an earlier version, of 25 parts or 24, is read as it is; one with another number is not read)
                    ["PasteLookLight"] = colours, ["PasteLookDark"] = colours.Substring(14),
                };
                appearance.ReadTransferAppearance(map);
                bool sameAsApp = appearance.ShownBar == UI.TransferBar.Chomper && !appearance.DarkTransfer &&
                    appearance.TransferLook(false)?[5] == 0x102035 && appearance.TransferLook(false).Length == UI.Settings.LookParts &&
                    appearance.TransferLook(true) == null && !appearance.TransferSquare;
                foreach (int parts in new[] { 31, 25, 24, 30 })
                {
                    var older = new UI.Settings();
                    older.ReadTransferAppearance(new System.Collections.Generic.Dictionary<string, string>
                        { ["PasteLookDark"] = string.Join(",", colours.Split(',').Take(parts)) });
                    sameAsApp &= older.TransferLook(true)?.Length == (parts != 30 ? parts : null);
                }
                foreach (var (style, bar) in new[] { ("Segments", UI.TransferBar.Blocks), ("Tide", UI.TransferBar.Sweep), ("Comet", UI.TransferBar.Sweep), ("Line", UI.TransferBar.Sweep) })
                {
                    var newer = new UI.Settings();
                    newer.ReadTransferAppearance(new System.Collections.Generic.Dictionary<string, string> { ["ProgressStyle"] = style, ["TaskAnimation"] = "Still" });
                    sameAsApp &= newer.ShownBar == bar;
                }
                map["ProgressStyle"] = "Automatic";
                map["TaskAnimation"] = "Still";
                map["ClassicLayout"] = "True";
                map["PasteTheme"] = "Dark";
                appearance.ReadTransferAppearance(map);
                bool own = appearance.ShownBar == UI.TransferBar.Still && appearance.DarkTransfer &&
                    appearance.TransferLook(false) == null && !appearance.TransferSquare;
                map.Remove("PasteTheme");
                appearance.ReadTransferAppearance(map);
                bool square = appearance.TransferSquare;
                map["ClassicLayout"] = "False";
                map["Theme"] = "ClassicDark";
                appearance.ReadTransferAppearance(map);
                square &= appearance.TransferSquare && appearance.DarkTransfer;
                var keptSquare = UI.Settings.Current.PasteTheme;
                UI.Settings.Current.PasteTheme = UI.TransferTheme.Dark;
                int roundOptions = WindowOptions();
                UI.Settings.Current.PasteTheme = keptSquare;
                Check(bars.SequenceEqual(new[] { 0, 1, 2, 3, 4 }) && sameAsApp && own && square && (roundOptions & 8192) == 0 &&
                    UI.Settings.GdiColor(0x102030) == 0x302010,
                    "The window takes the transfer bar, SpaceTide's own look and its square corners from Settings, and a look it cannot read is its own");
                Cli.DropFixtures.Run(ReadDrop, Check);
                Cli.CopyFixtures.Run(root, Check);
                picturesBeside = output;
                NativeTransfers(root, Check);
                Check(PasteDesktopEnd() == 1, "The desktop of these checks closes again");
            }
            catch (Exception ex) { log.AppendLine("FAIL " + ex); passed = false; }
            File.WriteAllText(Path.Combine(output, "fixtures.txt"), log.ToString());
            return passed ? 0 : 1;
        }
        if (args.Length == 3 && args[0] == "--test-share")
        {
            var root = NewFolder(args[1]);
            var log = new StringBuilder();
            bool ok = Cli.CopyFixtures.Network(log, root, args[2]);
            File.WriteAllText(Path.Combine(root, "share.txt"), log.ToString());
            return ok ? 0 : 1;
        }
        if (args.Length < 2 || args[0] != "--bench-paste") return 2;
        var folder = new DirectoryInfo(args[1]);
        if (folder.Name != "also" || folder.Parent?.Name != "to" || folder.Parent.Parent == null ||
            !folder.Exists || !args.Contains("--taken") && folder.EnumerateFileSystemInfos().Any()) return 2;
        destination = folder.FullName;
        string source = Path.Combine(folder.Parent.Parent.FullName, "from");
        int from = Array.IndexOf(args, "--bench-source");
        if (from >= 0)
        {
            // For --bench-copy --to, keep the generated tree name identical on the two volumes.
            if (from + 1 >= args.Length) return 2;
            var other = new DirectoryInfo(args[from + 1]);
            if (other.Name != "from" || other.Parent?.Name != folder.Parent.Parent.Name ||
                other.Root.FullName == folder.Root.FullName || !other.Exists) return 2;
            source = other.FullName;
        }
        // --entries picks what the folder holds, files and folders, as File Explorer hands them over: saying which of
        // them are folders, as its list on the clipboard does (see Folders).
        bool entries = args.Contains("--entries");
        // --beside <name> (with --taken) pastes the file of that name in the folder into the folder itself, as a paste
        // beside its original does: a numbered copy.
        int besideAt = Array.IndexOf(args, "--beside");
        if (besideAt >= 0 && (besideAt + 1 >= args.Length || entries || !File.Exists(Path.Combine(folder.FullName, args[besideAt + 1])))) return 2;
        var paths = besideAt >= 0 ? new[] { Path.Combine(folder.FullName, args[besideAt + 1]) } :
            entries ? Directory.GetFileSystemEntries(source) : args.Contains("--individual") ? Directory.GetFiles(source) : new[] { source };
        sources = paths.Select(path => ShellIntegration.TransferPath(path)).ToArray();
        if (sources.Length == 0 || sources.Any(p => p == null)) return 2;
        if (entries)
        {
            picked = sources.Length;
            folders = paths.Count(Directory.Exists);
            kindsRead = true;
        }
        int at = Array.IndexOf(args, "--paste-times");
        if (at >= 0)
        {
            if (at + 1 >= args.Length) return 2;
            timing = args[at + 1];
            CopyRun.StartPipeLog();
        }
        expectVerification = args.Contains("--verify");
        // A trace also times the first and the latest completed write. Paired timings leave it off.
        if (args.Contains("--paste-trace"))
        {
            CopyRun.AfterWriteForTests = (h, at, n) => { Mark(20); Mark(32); };
            CopyRun.OnlyTimed = true;
            CopyRun.StageForTests = id => Mark(id);
        }
        // Each direct request needs whole 4 KiB sectors. A stream also uses a second
        // slot to compare named data. Reject invalid overrides before allocating.
        long kib = Number(args, "--chunk", args.Contains("--chunk") ? -1 : 0);
        long slots = Number(args, "--buffers", args.Contains("--buffers") ? -1 : 0);
        if (kib < 0 || kib > 65536 || (kib & 3) != 0 || slots < 0 || slots == 1 || slots > 64) return 2;
        long first = Number(args, "--first-kib", args.Contains("--first-kib") ? -1 : 0);
        if (first < 0 || first > 65536 || (first & 3) != 0 || (kib > 0 && first > kib)) return 2;
        staggerFirst = args.Contains("--stagger-first");
        if (staggerFirst && (first == 0 || first == kib || expectVerification || sources.Length != 2)) return 2;
        tuneFirst = (int)first << 10;
        tuneChunk = (int)kib << 10;
        tuneBuffers = (int)slots;
        withoutFileList = args.Contains("--no-file-list");
        // --no-spread writes each file with one thread; --spread-up-to <files> has several write each file of so long a selection
        noSpread = args.Contains("--no-spread");
        tuneSpread = (int)Number(args, "--spread-up-to", 0);
        if (args.Contains("--engine"))
        {
            using (stop = new())
            {
                progress = new();
                var result = Transfer(destination, expectVerification, false);
                return Success(result) && CorrectMode(result) ? 0 : 1;
            }
        }
        flags = expectVerification ? 3 : 1;
        // --prompt asks first and confirms at the first paint, as PasteAsks=True does. Without it
        // the copy starts at once. A copy that did all it was asked then ends as the real paste does: without
        // a window when it ends before the window is due, otherwise its window closes by itself; --report
        // keeps the window and its report as PasteReport=True does. Where there is a window, --wait-window
        // ends only when it has painted the report or closed; otherwise the timed process leaves as soon as
        // the copy is complete.
        ask = args.Contains("--prompt");
        // --replace-older is PasteReplaceOlder=True. Without it --answer yes, no or cancel answers the question
        // about older files, which nobody is there to answer in a timed run; unanswered, they stay.
        replaceOlder = args.Contains("--replace-older");
        at = Array.IndexOf(args, "--answer");
        if (at >= 0) answerForTests = args[at + 1] == "yes" ? 6 : args[at + 1] == "cancel" ? 2 : 7;
        pasteVerify = expectVerification;
        // --chosen: whether it is checked is chosen in its window while it runs, and looked at by who chose (AutoVerifyStep).
        chosenInWindow = args.Contains("--chosen");
        verifyAfter = args.Contains("--verify-after");
        if (verifyAfter)
        {
            if (expectVerification) return 2;
            flags |= 128;
            windowAfter = 0;
        }
        pasteReport = args.Contains("--report");
        // --verify-later copies without a check, keeps its report, clicks its Verify there, and expects every copy checked
        // then, each file shown checked in its list.
        verifyLater = args.Contains("--verify-later");
        if (verifyLater)
        {
            if (expectVerification || verifyAfter) return 2;
            flags |= 32;
            pasteReport = true;
            windowAfter = 0;
        }
        // --slow-write-check <ms> (with --verify-later) holds each file the write check of a copy that finished early sends
        // to the drive that long (WriteCheck), as a hard drive does a large file: Verify, clicked meanwhile, waits for it,
        // and then passes. The check counts the files it held.
        at = Array.IndexOf(args, "--slow-write-check");
        if (at >= 0)
        {
            if (at + 1 >= args.Length || !verifyLater) return 2;
            int hold = int.Parse(args[at + 1], CultureInfo.InvariantCulture);
            holdWrites = true;
            WriteCheck.FailForTests = file =>
            {
                Interlocked.Increment(ref writesHeld);
                Thread.Sleep(hold);
                return false;
            };
        }
        // --name-at-once gives a large file its name without waiting for the drive, as PasteNameAtOnce=True does.
        pasteAtOnce = args.Contains("--name-at-once");
        waitWindow = args.Contains("--wait-window") || verifyLater;
        // The window of a started paste waits for the copy to end or to have run a moment.
        // --window-now builds it at once and --window-after <ms> sets the wait.
        if (args.Contains("--window-now")) windowAfter = 0;
        at = Array.IndexOf(args, "--window-after");
        if (at >= 0) windowAfter = int.Parse(args[at + 1], CultureInfo.InvariantCulture);
        aheadMode = args.Contains("--no-ahead") ? 1 : args.Contains("--ahead") ? 2 : 0;
        tuneThreads = (int)Number(args, "--threads", 0);
        tuneLarge = (int)Number(args, "--large-at-once", -1);
        tuneDirectFrom = Number(args, "--direct-from", 0);
        tuneCached = args.Contains("--cached");
        at = Array.IndexOf(args, "--window-order");
        if (at >= 0) orderFile = args[at + 1];
        // --show-files opens the window with its list of files shown. With ST_PICTURES naming a folder, the window is
        // pictured there: the question, if it asks, and the list a while into the copy, one of its files skipped.
        if (args.Contains("--show-files"))
        {
            filesOn = true;
            flags |= 256;
        }
        picturing = Environment.GetEnvironmentVariable("ST_PICTURES") != null;
        // --review asks about each file that is there already, as Paste with SpaceTide… does. Pictured, the first question
        // is pictured once it has been on screen a second (conflict), and answered Cancel.
        if (args.Contains("--review"))
        {
            reviewNames = true;
            int ticks = 0;
            if (picturing)
                UI.PasteConflict.ShownForTests = window =>
                {
                    if (++ticks < 9) return false;
                    PastePictureOf(window, "conflict");
                    return true;
                };
        }
        at = Array.IndexOf(args, "--picture-at");
        if (at >= 0) pictureAt = args[at + 1].Split(',').Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
        // --close-question-at <percent>: there the window's X is pressed, and its question pictured (close-question) and
        // answered Keep going.
        at = Array.IndexOf(args, "--close-question-at");
        if (at >= 0) closeQuestionAt = int.Parse(args[at + 1], CultureInfo.InvariantCulture);
        // (and then the copy goes slowly enough for the list to be pictured while it runs)
        if (picturing && filesOn) CopyRun.AfterWriteForTests = (handle, offset, length) => Thread.Sleep(30);
        // --slow copies slowly enough for another paste to come while it runs, and --in-list makes its window a real
        // transfer's, in the list of transfers, as the check of a paste of the same items does (AlreadyGoing).
        // --slow: each write is held back a while (40 ms, or as many as follow it), as on a slow drive.
        int slow = Array.IndexOf(args, "--slow");
        if (slow >= 0)
        {
            int wait = slow + 1 < args.Length && int.TryParse(args[slow + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int ms) ? ms : 40;
            CopyRun.AfterWriteForTests = (handle, offset, length) => Thread.Sleep(wait);
        }
        if (args.Contains("--in-list")) flags &= ~3;
        // --move moves what was picked, as a paste after Cut does.
        if (args.Contains("--move")) move = true;
        return -1;
    }

    // The app takes a region's formats from Windows, and so must the window of a paste: what Windows itself writes, for each
    // region both know. Two are left out: one has an era in its dates, which .NET names by itself, and the POSIX one has no
    // thousands. Returns the regions that differ.
    static string RegionFixtures()
    {
        var wrong = new StringBuilder();
        var when = new DateTime(2026, 3, 4, 20, 42, 7);
        var time = new SystemTime { Year = 2026, Month = 3, Day = 4, Hour = 20, Minute = 42, Second = 7 };
        const uint shortDate = 0x80000001, plain = 0x80000000;
        int known = 0;
        foreach (var region in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            var text = new char[200];
            string Read(int length) => length > 0 ? new string(text, 0, length - 1) : null;
            string day = Read(GetDateFormatEx(region.Name, shortDate, time, null, text, text.Length, null));
            string clock = Read(GetTimeFormatEx(region.Name, plain, time, null, text, text.Length));
            string number = Read(GetNumberFormatEx(region.Name, plain, "1234567.89", IntPtr.Zero, text, text.Length));
            if (day == null || clock == null || number == null || region.Name is "la-VA" or "en-US-POSIX") continue;
            known++;
            Region.Use(region.Name);
            string shown = Region.Unmarked(Format.Exact(when)), expected = Region.Unmarked(day + "  " + clock);
            string sum = 1234567.89.ToString("N2", CultureInfo.CurrentCulture);
            if (shown != expected || sum != number) wrong.Append($"{region.Name}: {shown}, {sum}, not {expected}, {number}; ");
        }
        Region.Use("");
        if (known < 300) wrong.Append($"only {known} regions compared");
        return wrong.ToString();
    }

    [StructLayout(LayoutKind.Sequential)]
    sealed class SystemTime { public short Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetDateFormatEx(string region, uint flags, SystemTime time, string format, [Out] char[] text, int length, string calendar);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetTimeFormatEx(string region, uint flags, SystemTime time, string format, [Out] char[] text, int length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetNumberFormatEx(string region, uint flags, string value, IntPtr format, [Out] char[] text, int length);

    // The copy is complete and every file is closed. The real window stays for the report;
    // a timed run has nothing more to do, so it does not wait for the window to be built.
    static void Leave(System.Threading.Tasks.Task<CopyResult> done)
    {
        int code = 1;
        if (done.Status == System.Threading.Tasks.TaskStatus.RanToCompletion)
        {
            var r = done.Result;
            timed = r;
            if (Success(r) && CorrectMode(r)) code = 0;
        }
        // (as the real paste ends: the files of a copy that finished early sent to the drive first)
        TellUnwritten();
        WriteTiming();
        Mark(19);
        TerminateProcess(new IntPtr(-1), code);
    }

    // --window-order <file> writes down the window's controls from first to last at the question, in
    // progress and at the end, for the check that a control made later still takes its place.
    static string orderFile;
    static unsafe void NoteOrder(string when)
    {
        if (orderFile == null) return;
        char* order = stackalloc char[32];
        int n = PasteOrder(order, 32);
        File.AppendAllText(orderFile, when + " " + new string(order, 0, n) + "\r\n");
    }

    static int answerForTests = 7;

    // The list of files pictured (see --show-files): once the copy is a third of the way, a file four rows below the
    // one being copied is skipped, and the window is pictured just after the copy has passed it, so that the list shows
    // files done, the skipped one, the one being copied and the next ones, under the graph so far. A moment missed
    // skips another file and waits for that one.
    static bool picturing;
    static int pictureStep, pictureSkip = -1;
    // --picture-at 2,60 pictures it instead when the copy is that many percent of the way: "at-2", "at-60".
    static int[] pictureAt;
    static int pictureNext, closeQuestionAt = -1;

    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern void PasteAskClose();

    static void Picture(double fraction)
    {
        var files = rows;
        if (closeQuestionAt >= 0 && picturing && fraction * 100 >= closeQuestionAt)
        {
            closeQuestionAt = -1;
            PasteAskClose();
        }
        if (pictureAt != null)
        {
            if (!picturing || pictureNext >= pictureAt.Length || fraction * 100 < pictureAt[pictureNext]) return;
            ShowFiles();
            PastePicture("at-" + pictureAt[pictureNext++].ToString(CultureInfo.InvariantCulture));
            return;
        }
        if (!picturing || !filesOn || pictureStep > 1 || files == null) return;
        files.Look();
        int at = files.Current();
        if (pictureStep == 0 && fraction >= 0.3 && at >= 0 && at + 4 < files.Count && files.Skip(at + 4))
        {
            pictureSkip = at + 4;
            pictureStep = 1;
        }
        else if (pictureStep == 1 && at > pictureSkip && at <= pictureSkip + 2)
        {
            ShowFiles();
            pictureStep = PastePicture("files") == 1 ? 2 : 3;
        }
        else if (pictureStep == 1 && at > pictureSkip + 2) pictureStep = 0;
    }

    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern int PastePicture(string name);
    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern int PastePictureOf(IntPtr window, string name);

    static bool VerifiedBytesMatch(CopyResult result) =>
        result.Checked == checked(result.Bytes + result.StreamBytes);

    // later: the copy was checked once it was done (its Verify).
    static bool CorrectMode(CopyResult result, bool later = false) =>
        (chosenInWindow && !later || result.Verified == (expectVerification || verifyAfter || later)) &&
        (!verifyAfter && !later && !(chosenInWindow && result.Verified) || result.Checked == result.Bytes && progress.Phase == 4 && progress.FilesChecked() == result.Files) &&
        (!verifyLater || (later ? result.CheckLater == null && ShownChecked() : result.CheckLater != null)) &&
        (!holdWrites || !later || Volatile.Read(ref writesHeld) > 0) &&
        (!expectVerification || VerifiedBytesMatch(result)) &&
        (tuneFirst == 0 || CopyRun.NativeStreams > 0) &&
        (!staggerFirst || result.Files == 2 && CopyRun.NativeStreams == 2);

    // Each file of the copy shows as checked in its list.
    static bool ShownChecked()
    {
        var shown = rows;
        if (shown == null || shown.Count == 0) return false;
        for (int row = 0; row < shown.Count; row++)
            // (a file skipped while it copied has no copy to check)
            if (shown.State(row) != UI.TransferRows.Verified && shown.State(row) != UI.TransferRows.Skipped) return false;
        return true;
    }

    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteScrollCheck();

    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern unsafe int PasteFilesCheck(int count, delegate* unmanaged<int, char*, int, int> read, string states);

    // Row n of the check's list: "File n.bin", in a folder of its hundred, in state n % 5.
    [UnmanagedCallersOnly]
    static unsafe int NumberedRow(int row, char* text, int capacity)
    {
        if (text == null) return row % 5;
        string line = $"File {row}.bin\tPart {row / 100}\t{row} KB";
        if (capacity <= line.Length) return -1;
        line.AsSpan().CopyTo(new Span<char>(text, line.Length));
        text[line.Length] = '\0';
        return row % 5;
    }

    // A list as File Explorer puts it on the clipboard (CIDA): the folder, then each item, every one a chain of parts
    // ending in two zero bytes, the last part of an item saying whether it is a file (0x32) or a folder (0x31).
    static unsafe bool PickedFixtures()
    {
        static byte[] List(params byte[] kinds)
        {
            var items = new System.Collections.Generic.List<byte[]>();
            items.Add(new byte[] { 0, 0 });   // (the folder they are in: the desktop's own, an empty chain)
            foreach (byte kind in kinds) items.Add(new byte[] { 5, 0, 0x1F, 0x50, 0, 6, 0, kind, 0, 0x41, 0x42, 0, 0 });
            int at = 4 + 4 * items.Count;
            var data = new System.Collections.Generic.List<byte>(BitConverter.GetBytes(kinds.Length));
            foreach (var item in items) { data.AddRange(BitConverter.GetBytes(at)); at += item.Length; }
            foreach (var item in items) data.AddRange(item);
            return data.ToArray();
        }
        int Kinds(byte[] data, int items) { fixed (byte* p = data) return PickedKinds.Folders(p, data.Length, items); }
        static string Picked(long count, long folders) => UI.Views.ToolList.Picked(count, folders);
        static string Count(long count, string one, string many) => UI.Views.ToolList.Count(count, one, many);
        static string From(string[] paths) => UI.Views.ToolList.From(paths);
        var mixed = List(0x32, 0x31, 0x31, 0x32, 0x32);
        var cut = List(0x32, 0x31);
        return Kinds(mixed, 5) == 2 && Kinds(List(0x32), 1) == 0 && Kinds(mixed, 4) == -1 && Kinds(List(0x32, 0x40), 2) == -1 &&
            Kinds(cut[..^3], 2) == -1 && Kinds(List(0x33), 1) == -1 && Kinds(cut, 2) == 1 &&
            Picked(7, 2) == string.Format(UI.Words.Get("{0} and {1}"), Picked(5, 0), Picked(2, 2)) && Picked(5, 0) == Count(5, "file", "files") &&
            Picked(2, 2) == Count(2, "folder", "folders") && Picked(7, -1) == Count(7, "item", "items") && Picked(7, 9) == Picked(7, -1) &&
            From(new[] { @"D:\Photos\a.jpg", @"d:\photos\Album\" }) == @"D:\Photos" && From(new[] { @"D:\a", @"D:\b" }) == @"D:\" &&
            From(new[] { @"D:\Photos\a", @"D:\Photo\b" }) == UI.Words.Get("Several folders") &&
            From(new[] { @"D:\a", @"E:\b" }) == UI.Words.Get("Several folders");
    }

    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern unsafe int PasteDrop(byte* data, nuint bytes, delegate* unmanaged<char*, int, int> add);

    static unsafe string[] ReadDrop(byte[] block)
    {
        drop = new();
        try
        {
            fixed (byte* data = block)
                return PasteDrop(data, (nuint)block.Length, &AddSource) == 1 ? drop.ToArray() : null;
        }
        finally { drop = null; }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern bool CreateHardLinkW(string name, string existing, IntPtr security);

    static void CheckLinkedReplacement(string root, string[] files, Action<bool, string> check)
    {
        string target = NewFolder(Path.Combine(root, "replace-linked"));
        string[] inputs = { files.First(f => new FileInfo(f).Length == 4096),
                            files.First(f => new FileInfo(f).Length == CopyRun.LargeFrom) };
        foreach (string source in inputs)
        {
            string path = Path.Combine(target, Path.GetFileName(source));
            string other = path + ".other";
            File.WriteAllText(other, "original");
            if (!CreateHardLinkW(path, other, IntPtr.Zero))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());

            CopyResult Replace(bool failFlush)
            {
                var plan = CopyPlan.Make(new[] { source }, target, CopyClash.Replace, 1, CancellationToken.None);
                return CopyRun.Run(plan, new CopyOptions { FailFlush = failFlush }, CancellationToken.None);
            }
            if (new FileInfo(source).Length >= CopyRun.LargeFrom)
            {
                var failed = Replace(true);
                check(failed.Failed == 1 && failed.Files == 0 && File.ReadAllText(path) == "original" &&
                    File.ReadAllText(other) == "original", "a failed flush preserves both names of a linked destination");
            }
            var copied = Replace(false);
            check(Success(copied) && copied.Files == 1 && !copied.Verified &&
                Core.Organize.OrganizeRun.SameContents(source, path, CancellationToken.None) &&
                File.ReadAllText(other) == "original", "replacing " + Path.GetFileName(path) + " leaves the other hard link intact");
        }
        check(Directory.GetFiles(target).Length == inputs.Length * 2, "linked replacements leave no unfinished files");
    }

    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int QuietCount();
    [DllImport("ntdll.dll")]
    static extern unsafe int NtQueryInformationThread(IntPtr thread, int kind, int* value, int length, IntPtr got);

    // What is read and written so that Windows takes no note of it (Quietly in CopyData.cpp) has the same bytes, whether all of
    // the file is in memory, a part or nothing, and the thread is afterwards as it was. Every way of copying uses it.
    static unsafe void Quiet(string root, Action<bool, string> check)
    {
        string folder = NewFolder(Path.Combine(root, "quiet")), file = Path.Combine(folder, "in.bin"), copy = Path.Combine(folder, "out.bin");
        const int Mb = 1 << 20;
        var bytes = new byte[3 * Mb + 123];
        var random = new Random(1222);
        random.NextBytes(bytes);
        File.WriteAllBytes(file, bytes);
        int Priority()
        {
            int level = -1;
            return NtQueryInformationThread(new IntPtr(-2), 22, &level, 4, IntPtr.Zero) == 0 ? level : -1;
        }
        int usual = Priority();
        var block = new byte[Mb];
        foreach (string there in new[] { "nothing", "a part", "all" })
        {
            bool same = true, back = true;
            foreach (int before in new[] { 0, 1, 2 })
            {
                using (File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, (FileOptions)0x20000000)) { }   // out of memory
                using var opened = File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.Read, there == "a part" ? FileOptions.RandomAccess : FileOptions.SequentialScan);
                if (there == "a part")      // (the very pages that are asked for first)
                    for (int at = 0; at < 3 * Mb; at += Mb) { RandomAccess.Read(opened, block.AsSpan(0, 4096), at + Mb / 4); RandomAccess.Read(opened, block.AsSpan(0, 4096), at + Mb / 2); }
                if (there == "all") File.ReadAllBytes(file);
                int missing = before;
                fixed (byte* data = block)
                {
                    for (int at = 0; at < bytes.Length; at += Mb)
                    {
                        int n = Math.Min(Mb, bytes.Length - at);
                        Array.Clear(block);
                        same &= CopyRun.QuietRead(opened.DangerousGetHandle(), data, Mb, at, bytes.Length, out var io, ref missing) == 0 &&
                            (long)io.Information == n && block.AsSpan(0, n).SequenceEqual(bytes.AsSpan(at, n));
                        back &= Priority() == usual;
                    }
                    same &= CopyRun.QuietRead(opened.DangerousGetHandle(), data, Mb, bytes.Length, bytes.Length, out _, ref missing) == CopyNative.STATUS_END_OF_FILE;
                }
            }
            check(same && back && usual == 2, $"a quiet read brings the whole file with {there} of it in memory, and leaves the thread as it was (priority {usual}, then {Priority()})");
        }
        bool written = true;
        fixed (byte* data = bytes)
        {
            using (var opened = File.OpenHandle(copy, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                for (int at = 3 * Mb; at >= 0; at -= Mb)     // (its end first)
                {
                    int n = Math.Min(Mb, bytes.Length - at);
                    written &= CopyRun.QuietWrite(opened.DangerousGetHandle(), data + at, n, at, out var io) == 0 && (long)io.Information == n && Priority() == usual;
                }
            using var closed = File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            written &= CopyRun.QuietWrite(closed.DangerousGetHandle(), data, 1, 0, out _) < 0 && Priority() == usual;
        }
        check(written && File.ReadAllBytes(copy).AsSpan().SequenceEqual(bytes) && File.ReadAllBytes(file).AsSpan().SequenceEqual(bytes),
            "a quiet write writes the whole file, says when it cannot, and leaves the thread as it was");

        void Counted(int files, int size, CopyOptions options, int expected, string what)
        {
            string from = NewFolder(Path.Combine(folder, what)), to = NewFolder(Path.Combine(folder, what + " copied"));
            for (int i = 0; i < files; i++)
            {
                var some = new byte[size];
                random.NextBytes(some);
                File.WriteAllBytes(Path.Combine(from, i + ".bin"), some);
            }
            string[] all = Directory.GetFiles(from);
            QuietCount();
            var r = CopyRun.Run(CopyPlan.Make(all, to, CopyClash.Skip, 4, CancellationToken.None), options, CancellationToken.None);
            int quiet = QuietCount();
            check(Success(r) && r.Files == files && quiet == expected &&
                all.All(f => Core.Organize.OrganizeRun.SameContents(f, Path.Combine(to, Path.GetFileName(f)), CancellationToken.None)),
                $"{what} go through Windows' memory quietly ({quiet} of {expected} parts)");
        }
        Counted(40, 24 << 10, new CopyOptions { NameAtOnce = true }, 80, "small files");
        Counted(10, 100 << 10, new CopyOptions { NameAtOnce = true }, 10, "files that are only read there");
        Counted(40, 24 << 10, new CopyOptions { Verify = true }, 40, "small files that are checked");
        Counted(1, 3 * Mb + 123, new CopyOptions { NameAtOnce = true }, 4, "files that several threads write");
    }

    // A file of its own written by several threads at once (CopyRun.Spread): afterwards whole and ordinary, and until then as
    // safe to pause, stop and fail as one written in order.
    static unsafe void Spreading(string root, Action<bool, string> check)
    {
        string from = NewFolder(Path.Combine(root, "spread-in")), to = NewFolder(Path.Combine(root, "spread-out"));
        var random = new Random(1221);
        const int Mb = 1 << 20;
        // around a sector, a block and the first size that is copied this way, and from where the blocks grow (64 of them)
        int[] sizes = { 2 * Mb - 1, 2 * Mb, 2 * Mb + 1, 3 * Mb - 4096, 3 * Mb + 4095, 8 * Mb + 4097, 64 * Mb, 64 * Mb + 1 };
        string[] files = sizes.Select(n => Path.Combine(from, n + ".bin")).ToArray();
        for (int i = 0; i < files.Length; i++)
        {
            var bytes = new byte[sizes[i]];
            random.NextBytes(bytes);
            File.WriteAllBytes(files[i], bytes);
            if (i == 4) File.WriteAllText(files[i] + ":notes", "beside it");
            File.SetCreationTimeUtc(files[i], new DateTime(2001, 2, 3, 4, 5, i, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(files[i], new DateTime(2002, 3, 4, 5, 6, i, DateTimeKind.Utc));
        }
        File.SetAttributes(files[1], FileAttributes.Hidden);
        File.SetAttributes(files[2], FileAttributes.ReadOnly);
        string Copy(string file) => Path.Combine(to, Path.GetFileName(file));
        // Nothing may tell it from a file written in order: its bytes, dates and streams, no sparse mark and no part without room.
        bool Whole(string file)
        {
            var (a, b) = (new FileInfo(file), new FileInfo(Copy(file)));
            if (!b.Exists || b.Length != a.Length || b.LastWriteTimeUtc != a.LastWriteTimeUtc || b.CreationTimeUtc != a.CreationTimeUtc ||
                (b.Attributes | FileAttributes.Archive) != (a.Attributes | FileAttributes.Archive)) return false;
            using var opened = File.Open(b.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            return CopyNative.Query(opened.SafeFileHandle.DangerousGetHandle(), out var info) && info.Allocated >= b.Length &&
                Core.Organize.OrganizeRun.SameContents(file, b.FullName, CancellationToken.None);
        }
        CopyResult Run(string[] picked, CopyOptions options, CancellationToken token = default, CopyProgress progress = null)
        {
            CopyRun.SpreadFiles = CopyRun.SpreadThrough = CopyRun.SpreadUndone = 0;
            return CopyRun.Run(CopyPlan.Make(picked, to, CopyClash.Replace, 1, CancellationToken.None), options, token, progress);
        }
        foreach (bool cold in new[] { false, true })
            foreach (string file in files)
            {
                var r = Run(new[] { file }, new CopyOptions { ForceColdSource = cold, NameAtOnce = true });
                int one = new FileInfo(file).Length >= CopyRun.SpreadFrom ? 1 : 0;
                check(Success(r) && r.Files == 1 && CopyRun.SpreadFiles == one && CopyRun.SpreadThrough == (cold ? 0 : one) && CopyRun.SpreadUndone == 0 && Whole(file),
                    $"several threads write one file of {Path.GetFileNameWithoutExtension(file)} bytes, whole and ordinary, read {(cold ? "past" : "through")} Windows' memory");
            }
        foreach (var picked in new[] { files, files.Skip(6).ToArray(), files.Skip(4).Take(2).ToArray(), files.Skip(5).Take(2).ToArray() })
        {
            var r = Run(picked, new CopyOptions { SpreadUpTo = picked == files ? files.Length : 0 });
            check(Success(r) && r.Files == picked.Length && CopyRun.SpreadFiles == picked.Count(f => new FileInfo(f).Length >= CopyRun.SpreadFrom) &&
                CopyRun.SpreadUndone == 0 && picked.All(Whole) && r.TransferBufferBytes <= 128L * Mb,
                $"{picked.Length} files are each written by several threads, whole and ordinary, with {r.TransferBufferBytes / Mb} MiB of buffers");
        }
        var coldPair = files.Skip(6).ToArray();
        var direct = Run(coldPair, new CopyOptions { ForceColdSource = true });
        check(Success(direct) && direct.Files == 2 && CopyRun.SpreadFiles == 2 && CopyRun.SpreadThrough == 0 &&
            CopyRun.SpreadUndone == 0 && coldPair.All(Whole),
            "Paired direct reads keep both an aligned end and the last single byte after a short first block");
        // Three shorter ones keep the drives busy with a thread each. A large file among them is still written by several.
        foreach (int skip in new[] { 3, 5 })
        {
            string[] picked = skip == 3 ? files.Skip(3).Take(3).ToArray() : files.Skip(3).Take(4).ToArray();
            var r = Run(picked, new CopyOptions());
            check(Success(r) && r.Files == picked.Length && CopyRun.SpreadFiles == picked.Length - 3 && CopyRun.SpreadUndone == 0 && picked.All(Whole),
                $"of {picked.Length} files with three shorter ones only the large are written by several threads ({CopyRun.SpreadFiles}), and all are whole");
        }

        // Refused, and undone by a failure on the way: what is left behind and what is said is as in order.
        string last = files[7], tail = files[5];
        string[] pair = { tail, files[4] };
        var refused = Run(pair, new CopyOptions { RefuseSpread = true, NameAtOnce = true });
        check(Success(refused) && refused.Files == 2 && CopyRun.SpreadUndone >= 1 && pair.All(Whole) && !Directory.GetFiles(to).Any(f => f.Contains(".~")),
            "a drive that does not let several threads write a file gets it from one, whole, and no other file is tried");
        void Keep(string file) { File.SetAttributes(Copy(file), FileAttributes.Normal); File.WriteAllText(Copy(file), "keep"); }
        bool Kept(string file) => File.ReadAllText(Copy(file)) == "keep" && Directory.GetFiles(to).Length == files.Length;
        foreach (string file in new[] { tail, last })
        {
            Keep(file);
            string[] said = new string[2];
            bool kept = true;
            using (var held = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                held.Lock(6 * Mb, 4096);
                foreach (bool order in new[] { false, true })
                {
                    var r = Run(new[] { file }, new CopyOptions { NoSpread = order, ForceColdSource = true });
                    kept &= r.Failed == 1 && r.Files == 0 && CopyRun.SpreadUndone == (order ? 0 : 1) && Kept(file);
                    said[order ? 1 : 0] = string.Join("|", r.Errors);
                }
            }
            check(kept && said[0].Length > 0 && said[0] == said[1], $"a part that cannot be read leaves the old file of {new FileInfo(file).Length} bytes, and says the same: {said[0]} / {said[1]}");
            var failed = Run(new[] { file }, new CopyOptions { FailFlush = true });
            check(failed.Failed == 1 && failed.Files == 0 && CopyRun.SpreadFiles == 1 && Kept(file), "a file written by several threads takes no other's place if the drive did not confirm it");
        }

        // While it is written nobody else writes to either file. Stopped, or its item taken off, nothing of it stays.
        foreach (bool cold in new[] { false, true })
        {
            Keep(last);
            bool sourceShut = false, targetShut = false;
            int blocks = 0;
            using var stop = new CancellationTokenSource();
            var progress = new CopyProgress();
            bool Shut(string path)
            {
                try { using var writer = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete); return false; }
                catch (IOException ex) when ((ex.HResult & 0xffff) == 32) { return true; }
            }
            CopyRun.AfterWriteForTests = (h, at, n) =>
            {
                if (++blocks != 1) return;
                sourceShut = Shut(last);
                targetShut = Directory.GetFiles(to).Where(f => f.Contains(".~")).All(Shut);
                stop.Cancel();
            };
            CopyResult r;
            try { r = Run(new[] { last }, new CopyOptions { ForceColdSource = cold }, stop.Token, progress); }
            finally { CopyRun.AfterWriteForTests = null; }
            using (File.Open(last, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            check(sourceShut && targetShut && r.Stopped && r.Files == 0 && r.Failed == 0 && Kept(last) && progress.Bytes() < 64L * Mb,
                $"nobody writes to a file or its copy meanwhile, and Stop leaves the old file and nothing else (after {progress.Bytes() / Mb} MiB, cold {cold})");

            var plan = CopyPlan.Make(new[] { last }, to, CopyClash.Replace, 1, CancellationToken.None);
            var items = new CopyItems(plan, new[] { last });
            blocks = 0;
            CopyRun.AfterWriteForTests = (h, at, n) => { if (++blocks == 3) items.Set(0, CopyItems.Off); };
            try { r = CopyRun.Run(plan, new CopyOptions { Items = items, ForceColdSource = cold }, CancellationToken.None); }
            finally { CopyRun.AfterWriteForTests = null; }
            check(r.TakenOff == 1 && r.Files == 0 && r.Failed == 0 && blocks < 33 && Kept(last), $"an item taken off while several threads write it leaves nothing, after {blocks} blocks");

            // Paused, all of the threads stand still, and then go on to the end.
            var pause = new WorkPause();
            long stood = -1, moved = -1;
            blocks = 0;
            progress = new CopyProgress();
            CopyRun.AfterWriteForTests = (h, at, n) =>
            {
                if (++blocks != 1) return;
                pause.Set(true);
                System.Threading.Tasks.Task.Run(() =>
                {
                    Thread.Sleep(150);      // (each thread ends the block it was at)
                    stood = progress.Bytes();
                    Thread.Sleep(150);
                    moved = progress.Bytes() - stood;
                    pause.Set(false);
                });
            };
            try { r = Run(new[] { last }, new CopyOptions { ForceColdSource = cold, Pause = pause }, default, progress); }
            finally { CopyRun.AfterWriteForTests = null; }
            check(Success(r) && blocks == 33 && stood < 64L * Mb && moved == 0 && Whole(last), $"Pause holds every thread of a file ({stood / Mb} MiB, then {moved} bytes more), and the copy ends whole");
        }

        // What a copy may bring into memory is limited, but what is there already does not count. (The files are old, so not taken to be there.)
        string[] three = files.Skip(3).Take(3).ToArray();
        void OutOfMemory()
        {
            foreach (string file in three)
                using (File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, (FileOptions)0x20000000)) { }
        }
        var share = new CopyOptions { MemoryShare = 4 * Mb, NameAtOnce = true, FileLimit = 1, SpreadUpTo = three.Length };
        // (Windows keeps a file in memory as long as anything has it open, a virus scanner too, and may drop one read just now)
        CopyResult once, again;
        int first, second, tries = 0;
        do
        {
            if (tries > 0) Thread.Sleep(500);
            OutOfMemory();
            once = Run(three, share);
            first = CopyRun.SpreadThrough;
            foreach (string file in three) File.ReadAllBytes(file);
            again = Run(three, share);
            second = CopyRun.SpreadThrough;
        }
        while ((first != 1 || second != 2) && Success(once) && Success(again) && ++tries < 4);
        File.SetLastWriteTimeUtc(three[2], DateTime.UtcNow);
        var recent = Run(new[] { three[2] }, share);
        check(Success(once) && Success(again) && Success(recent) && three.All(Whole) && first == 1 && second == 2 && CopyRun.SpreadThrough == 1,
            $"a copy brings no more than its share into Windows' memory ({first} of 3 files), what is there already does not count ({second}), and a file just changed is looked for there ({CopyRun.SpreadThrough})");
        foreach (string file in files) File.SetAttributes(file, FileAttributes.Normal);
    }

    // Where a paste started by StaysQuick says how it went (SPACETIDE_TEST_PASTE), and what it is to do without.
    static string tell;
    static readonly string[] slowToLoad = { "user32", "gdi32", "comctl32", "uxtheme", "dwmapi", "shell32", "shcore", "ole32", "oleaut32", "combase", "rpcrt4", "advapi32", "bcrypt", "ucrtbase" };
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern IntPtr GetModuleHandleW(string name);
    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern unsafe int PasteAloneCheck(char* command, char* desktop);

    // one for all checks with windows of their own (TestDesk in PasteWindow.cpp)
    static readonly string Desktop = "PasteTests" + Guid.NewGuid().ToString("N");
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteDesktopEnd();

    static void Tell()
    {
        string loaded = string.Join(" ", slowToLoad.Where(name => GetModuleHandleW(name + ".dll") != IntPtr.Zero));
        File.WriteAllText(tell, $"loaded: {loaded}; by several threads: {CopyRun.SpreadFiles}, through memory: {CopyRun.SpreadThrough}, undone: {CopyRun.SpreadUndone}, quiet: {QuietCount()}");
    }

    // A change elsewhere, such as to the window or the settings, can make every paste slower without one wrong byte. So a paste
    // is started here as people start it, with the settings SpaceTide comes with: a short one is over without the window system,
    // COM and the shell, which take longer to load than it takes, and a larger one copies in the fastest way for its files.
    // (On a busy PC the window can become due before a paste ends. Then it is tried again.)
    static unsafe void StaysQuick(string root, Action<bool, string> check)
    {
        string folder = NewFolder(Path.Combine(root, "quick")), report = Path.Combine(folder, "told.txt");
        string from = NewFolder(Path.Combine(folder, "from"));
        var random = new Random(1223);
        string Make(string name, int size)
        {
            var bytes = new byte[size];
            random.NextBytes(bytes);
            File.WriteAllBytes(Path.Combine(from, name), bytes);
            return Path.Combine(from, name);
        }
        int Start(string command)
        {
            string data = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(folder, "settings"));
            Environment.SetEnvironmentVariable("SPACETIDE_TEST_PASTE", report);
            try
            {
                fixed (char* line = (command + '\0').ToCharArray(), desktop = Desktop)
                    return PasteAloneCheck(line, desktop);
            }
            finally
            {
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", data);
                Environment.SetEnvironmentVariable("SPACETIDE_TEST_PASTE", null);
            }
        }
        void Paste(string[] files, string expected, string what)
        {
            string list = Path.Combine(folder, "items.txt"), said = "";
            File.WriteAllLines(list, files);
            bool good = false;
            for (int round = 0; round < 3 && !good; round++)
            {
                string to = NewFolder(Path.Combine(folder, $"to {files.Length} {round}"));
                File.Delete(report);
                int code = Start($"\"{Environment.ProcessPath}\" copy \"*{list}\" \"{to}\"");
                said = File.Exists(report) ? File.ReadAllText(report) : "it said nothing, exit code " + code;
                good = code == 0 && said == expected && files.All(f =>
                    Core.Organize.OrganizeRun.SameContents(f, Path.Combine(to, Path.GetFileName(f)), CancellationToken.None));
            }
            check(good, $"{what} ({said})");
        }
        Paste(new[] { Make("note.txt", 3000) }, "loaded: ; by several threads: 0, through memory: 0, undone: 0, quiet: 2",
            "a paste of one small file loads nothing that takes longer than its copy");
        // (each small file is read through Windows' memory, and the large one in 17 blocks of 2 MiB; beside a large file the small ones are written past it)
        var mixed = Enumerable.Range(0, 40).Select(i => Make(i + ".bin", 24 << 10)).Append(Make("large.bin", 33 << 20)).ToArray();
        Paste(mixed, "loaded: ; by several threads: 1, through memory: 1, undone: 0, quiet: 57",
            "a paste as people start it writes a large file with several threads and leaves Windows no note of what it copied");
    }

    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteComCheck();

    // What is asked of Windows before a copy starts gets the same answers without the libraries behind it
    // (QuickStart.cpp, AppData.LocalFolder), and those that need the libraries still find them.
    static void StartingUp(Action<bool, string> check)
    {
        check(string.Equals(AppData.LocalFolder(), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), StringComparison.OrdinalIgnoreCase),
            "the settings are looked for in the folder Windows names");
        var names = new System.Collections.Generic.HashSet<Guid>();
        bool random = true;
        for (int i = 0; i < 4096; i++)
        {
            var name = Guid.NewGuid();
            random &= names.Add(name) && name.Version == 4 && (name.Variant & 0xC) == 0x8;
        }
        // (each bit but those six is one about as often as not)
        var ones = new int[128];
        foreach (var name in names)
        {
            byte[] bytes = name.ToByteArray();
            for (int bit = 0; bit < 128; bit++) ones[bit] += bytes[bit >> 3] >> (bit & 7) & 1;
        }
        check(random && ones.Count(n => n < 1700 || n > 2396) == 6, "random names are random");
        int com = PasteComCheck();
        check(com == 1, "the folder picker can be made on its own thread, and the runtime's threads stay where they were" + (com == 1 ? "" : $" (step {-com})"));
    }

    // Exercise the native window's actual Skip callback while workers change files between paints.
    static unsafe void CheckDisplayedFile(CopyPlan sample, Action<bool, string> check)
    {
        int folder = Array.FindIndex(sample.Count, n => n >= 2);
        int part = sample.PartOf[folder], first = sample.First[folder], active = first;
        var status = new CopyProgress { Phase = 1 };
        CopyRun.WorkingForTests(sample, status, (folder, CopyPlan.Key(part, active)));
        var shown = new UI.TransferRows(sample, status);
        var saved = (rows, stop, work);
        using var cancel = new CancellationTokenSource();
        try
        {
            rows = shown;
            stop = cancel;
            work = System.Threading.Tasks.Task.FromResult(new CopyResult());
            delegate* unmanaged<int, int, char*, int> command = &Dispatch;
            shown.Look();
            int row = shown.Current();
            sample.Parts[part].Result[first] = CopyPlan.Copied;
            active++;
            CopyRun.WorkingForTests(sample, status, (folder, CopyPlan.Key(part, active)));
            check(shown.CurrentName == sample.Parts[part].Name(first) && command(15, -1, null) == 0 && !shown.Items.Skipped(part, active),
                "Skip does not skip the next file when the one shown has just finished");
            shown.Look();
            check(shown.CurrentName == sample.Parts[part].Name(active) && command(15, -1, null) == 1 && shown.Items.Skipped(part, active),
                "Skip follows the displayed file after the next update");

            status.Phase = 4;
            shown.Checked(part, first, true);
            bool passed = shown.State(row) == UI.TransferRows.Verified;
            shown.PrepareCheck();
            bool waiting = shown.State(row) == UI.TransferRows.Done;
            CopyRun.WorkingForTests(sample, status, (folder, CopyPlan.Key(part, first)));
            status.Phase = 4;
            shown.Look();
            bool checking = shown.State(row) == UI.TransferRows.Verifying;
            shown.Checked(part, first, false);
            check(passed && waiting && checking && shown.State(row) == UI.TransferRows.Failed,
                "A new check clears an earlier success and shows the current result");
        }
        finally { (rows, stop, work) = saved; }
    }

    static void NativeTransfers(string root, Action<bool, string> check)
    {
        StartingUp(check);
        CheckEquality(check);
        var drive = VolumeInfo.ForPath(root);
        if (!drive.IsNtfs || drive.BusType != "NVMe" || drive.SeekPenalty != false)
            throw new IOException("The native transfer checks require a local NTFS NVMe volume.");
        string from = NewFolder(Path.Combine(root, "pipe-in"));
        string to = NewFolder(Path.Combine(root, "pipe-out"));
        var random = new Random(110);
        foreach (int n in new[] { 4095, 4096, 4097, 32 << 20, (33 << 20) + 7 })
        {
            var bytes = new byte[n];
            random.NextBytes(bytes);
            File.WriteAllBytes(Path.Combine(from, n + ".bin"), bytes);
        }
        string[] files = Directory.GetFiles(from);
        CheckLinkedReplacement(root, files, check);
        CheckDisplayedFile(CopyPlan.Make(new[] { from }, to, CopyClash.Skip, 1, CancellationToken.None), check);
        CopyResult Run(CancellationToken token, bool verify = false, bool prepared = false, bool steps = false)
        {
            var picked = CopyPlan.Make(files, to, CopyClash.Replace, 4, token);
            return CopyRun.Run(picked, new CopyOptions { Verify = verify, SourcePrepared = prepared, TimeSteps = steps, NoSpread = true }, token);
        }
        CopyRun.NativeFiles = CopyRun.NativeStreams = 0;
        var r = Run(CancellationToken.None, steps: true);
        check(r.Spent != null && r.Spent.Contains("samples 3)"), "step averages count only the three small files in a mixed selection");
        check(Success(r) && r.Files == 5 && CopyRun.NativeFiles == 3 && CopyRun.NativeStreams == 2 &&
            files.All(f => Core.Organize.OrganizeRun.SameContents(f, Path.Combine(to, Path.GetFileName(f)), CancellationToken.None)),
            "C++ sequential and pipelined copies preserve exact bytes at both sides of sector and block boundaries");
        r = Run(CancellationToken.None, true);
        check(Success(r) && r.Checked == r.Bytes && r.Verified && CopyRun.NativeFiles == 3 && CopyRun.NativeStreams == 2,
            "verification uses the full independent read-back path");
        files = files.Where(f => new FileInfo(f).Length >= CopyRun.LargeFrom).ToArray();
        int earlyWrites = 0;
        CopyRun.AfterWriteForTests = (h, at, n) => { if (at == 0 && n == 512 << 10) Interlocked.Increment(ref earlyWrites); };
        try
        {
            CopyRun.NativeStreams = 0;
            CopyRun.StartPipeLog();
            var shortStart = CopyPlan.Make(files, to, CopyClash.Replace, 4, CancellationToken.None);
            r = CopyRun.Run(shortStart, new CopyOptions { FirstChunk = 512 << 10, NoSpread = true }, CancellationToken.None);
            check(Success(r) && earlyWrites == 2 && files.All(f => Core.Organize.OrganizeRun.SameContents(
                f, Path.Combine(to, Path.GetFileName(f)), CancellationToken.None)),
                "a smaller first write preserves all bytes through the last partial sector");
            bool Complete(CopyRun.Sample s, long calls, long size) =>
                s.Calls == calls && s.Total >= s.Peak && s.Peak >= 0 && s.Offset >= 0 && s.Offset < size;
            var pipes = CopyRun.PipeLog.Where(p => p.Size != 0).ToArray();
            check(pipes.Length == 2 && pipes.All(p =>
            {
                long blocks = 1 + (p.Size - p.First + p.Chunk - 1) / p.Chunk;
                return p.First == 512 << 10 && Complete(p.Times.Read, blocks, p.Size) &&
                    Complete(p.Times.Write, blocks, p.Size);
            }), "native timings count every request including the short first and last blocks");
        }
        finally { CopyRun.AfterWriteForTests = null; CopyRun.PipeLog = null; }
        // Reuse one set of options across independent runs. Which reader arrives
        // first is immaterial, but only one of the two must take the shorter block.
        var staggered = new CopyOptions { FirstChunk = 512 << 10, StaggerFirst = true, NoSpread = true };
        foreach (bool prepared in new[] { false, true })
        {
            int shortReads = 0, regularReads = 0;
            staggered.SourcePrepared = prepared;
            CopyRun.NativeStreams = CopyRun.NativeFlushed = 0;
            CopyRun.AfterWriteForTests = (h, at, n) =>
            {
                if (at == 0 && n == 512 << 10) Interlocked.Increment(ref shortReads);
                if (at == 0 && n > 512 << 10) Interlocked.Increment(ref regularReads);
            };
            try
            {
                var picks = CopyPlan.Make(files, to, CopyClash.Replace, 4, CancellationToken.None);
                r = CopyRun.Run(picks, staggered, CancellationToken.None);
                check(Success(r) && r.Files == 2 && CopyRun.NativeStreams == 2 && CopyRun.NativeFlushed == 2 &&
                    shortReads == 1 && regularReads == 1 && files.All(f => Core.Organize.OrganizeRun.SameContents(
                        f, Path.Combine(to, Path.GetFileName(f)), CancellationToken.None)),
                    "staggered reads preserve both files and both flushes, prepared " + prepared);
            }
            finally { CopyRun.AfterWriteForTests = null; }
        }
        // A queue longer than the two active workers can reuse short direct buffers.
        string queued = NewFolder(Path.Combine(root, "queue-in"));
        string copies = NewFolder(Path.Combine(root, "queue-out"));
        string[] batch = files.Concat(files.Select(f => Path.Combine(queued, "more-" + Path.GetFileName(f)))).ToArray();
        for (int j = 0; j < files.Length; j++) File.Copy(files[j], batch[files.Length + j]);
        CopyRun.NativeStreams = 0;
        CopyRun.StartPipeLog();
        try
        {
            var plan = CopyPlan.Make(batch, copies, CopyClash.Skip, 4, CancellationToken.None);
            var copied = CopyRun.Run(plan, new CopyOptions { ForceColdSource = true, NoSpread = true }, CancellationToken.None);
            var pipes = CopyRun.PipeLog.Where(p => p.Size != 0).ToArray();
            check(Success(copied) && copied.Files == 4 && pipes.Length == 4 &&
                pipes.All(p => p.ReadMode == "direct" && p.Slots == 2 && p.Capacity == 2 << 20) &&
                batch.All(f => Core.Organize.OrganizeRun.SameContents(
                    f, Path.Combine(copies, Path.GetFileName(f)), CancellationToken.None)),
                "two direct workers reuse bounded buffers for four files including unaligned tails");
        }
        finally { CopyRun.PipeLog = null; }

        var stream = new byte[(1 << 20) + 17];
        random.NextBytes(stream);
        File.WriteAllBytes(files[0] + ":extra", stream);
        // More than 64 KiB of stream names forces the larger directory query.
        string Extra(int i) => ":" + new string('s', 220) + i;
        for (int i = 0; i < 150; i++) File.WriteAllBytes(files[1] + Extra(i), new byte[] { (byte)i });
        CopyRun.NativeStreams = CopyRun.NativeFlushed = 0;
        CopyRun.StartPipeLog();
        try
        {
            int sized = 0;
            CopyRun.AfterWriteForTests = (h, at, n) =>
            {
                if (at == 0 && n == (2 << 20) && CopyNative.HasLength(h, 32 << 20))
                    Interlocked.Increment(ref sized);
            };
            var cold = CopyPlan.Make(files, to, CopyClash.Replace, 4, CancellationToken.None);
            r = CopyRun.Run(cold, new CopyOptions { ForceColdSource = true, TimeSteps = true, NoSpread = true }, CancellationToken.None);
            var pipes = CopyRun.PipeLog.Where(p => p.Size != 0).ToArray();
            check(sized == 1, "only the aligned large file already has its final length at the first direct write");
            check(r.Spent == null && pipes.Length == 2 && pipes.All(p => p.ReadMode == "direct"),
                "direct large readers report their source path without a small-file average");
            check(Success(r) && r.Files == 2 && CopyRun.NativeFlushed == 2 && pipes.Length == 2 &&
                pipes.All(p => p.Slots == 2 && p.Chunk == 2 << 20 && p.Capacity == p.Chunk) &&
                files.All(f => Core.Organize.OrganizeRun.SameContents(
                    f, Path.Combine(to, Path.GetFileName(f)), CancellationToken.None)) &&
                File.ReadAllBytes(Path.Combine(to, Path.GetFileName(files[0])) + ":extra").SequenceEqual(stream) &&
                Enumerable.Range(0, 150).All(i => File.ReadAllBytes(
                    Path.Combine(to, Path.GetFileName(files[1])) + Extra(i)).SequenceEqual(new byte[] { (byte)i })),
                "two direct readers use bounded slots and flush both complete files with their named data");
        }
        finally { CopyRun.PipeLog = null; CopyRun.AfterWriteForTests = null; }
        // A mixed move (more small files than workers, flushed together) sizes its aligned large copy ahead too, but
        // leaves the last sector to the last write: until the last block arrives the copy is shorter than its
        // original, so the length checks before removal still mean something.
        string moving = NewFolder(Path.Combine(root, "pipe-move-in"));
        string moved = NewFolder(Path.Combine(root, "pipe-move-out"));
        string[] originals = files.Select(f => Path.Combine(moving, Path.GetFileName(f)))
            .Concat(Enumerable.Range(0, 64).Select(j => Path.Combine(moving, "small-" + j + ".bin"))).ToArray();
        for (int j = 0; j < files.Length; j++) File.Copy(files[j], originals[j]);
        for (int j = files.Length; j < originals.Length; j++) File.WriteAllBytes(originals[j], new byte[4000 + j]);
        bool otherDrive = CopyPlan.OtherDriveForTests;
        int ahead = 0, whole = 0;
        CopyRun.AfterWriteForTests = (h, at, n) =>
        {
            if (at == 0 && CopyNative.HasLength(h, (32 << 20) - 4096)) Interlocked.Increment(ref ahead);
            if (at + n < 32 << 20 && CopyNative.HasLength(h, 32 << 20)) Interlocked.Increment(ref whole);
        };
        try
        {
            CopyPlan.OtherDriveForTests = true;
            r = CopyRun.Run(CopyPlan.Make(originals, moved, CopyClash.Skip, 4, CancellationToken.None, move: true),
                new CopyOptions { Move = true, SkipMoveVerification = true, ForceColdSource = true }, CancellationToken.None);
        }
        finally { CopyPlan.OtherDriveForTests = otherDrive; CopyRun.AfterWriteForTests = null; }
        check(Success(r) && r.Files == originals.Length && r.Removed == originals.Length && ahead == 1 && whole == 0 &&
            !originals.Any(File.Exists) &&
            files.All(f => Core.Organize.OrganizeRun.SameContents(f, Path.Combine(moved, Path.GetFileName(f)), CancellationToken.None)),
            $"a move sizes its aligned large copy ahead but leaves the last sector to the last write, ahead {ahead}, whole {whole}");
        // The hook sees both primary files and their named streams. Count each
        // first block, all full blocks and the sector-padded tails separately.
        int firstBlocks = 0, fullBlocks = 0, tails = 0;
        CopyRun.AfterWriteForTests = (h, at, n) =>
        {
            if (at == 0 && n == (1 << 20)) Interlocked.Increment(ref firstBlocks);
            if (n == (1 << 20)) Interlocked.Increment(ref fullBlocks);
            if (n == 4096) Interlocked.Increment(ref tails);
        };
        try { r = Run(CancellationToken.None, prepared: true); }
        finally { CopyRun.AfterWriteForTests = null; }
        check(firstBlocks == 3 && fullBlocks == 32 + 33 + 1 && tails == 2,
            $"prefetched writes across three streams, first {firstBlocks}, full {fullBlocks}, padded {tails}");
        check(Success(r) && !r.Verified && r.Files == 2 &&
            files.All(f => Core.Organize.OrganizeRun.SameContents(f, Path.Combine(to, Path.GetFileName(f)), CancellationToken.None)) &&
            File.ReadAllBytes(Path.Combine(to, Path.GetFileName(files[0])) + ":extra").SequenceEqual(stream),
            "prefetched copies preserve the partial tail and a named stream larger than the reduced buffer");
        string many = Path.Combine(to, Path.GetFileName(files[1]));
        check(Enumerable.Range(0, 150).All(i => File.ReadAllBytes(many + Extra(i)).SequenceEqual(new byte[] { (byte)i })),
            "prefetched copies preserve a stream listing larger than 64 KiB");
        var longStream = new byte[(2 << 20) + 17];
        random.NextBytes(longStream);
        File.WriteAllBytes(files[0] + ":extra", longStream);
        // One worker starts with a cached file, then has to grow its buffers for
        // a direct read. Exercise the same transition if the native reader cannot start.
        foreach (bool fallback in new[] { false, true })
        {
            var options = new CopyOptions { SourcePrepared = true, LargeAtOnce = 1, LargeChunk = 4 << 20,
                LargeBuffers = 2, NoNativeReader = fallback, NoSpread = true };
            var selected = CopyPlan.Make(files, to, CopyClash.Replace, 4, CancellationToken.None);
            CopyRun.NativeStreams = 0;
            CopyRun.StartPipeLog();
            CopyRun.AfterWriteForTests = (h, at, n) => options.ForceColdSource = true;
            try
            {
                r = CopyRun.Run(selected, options, CancellationToken.None);
                var log = CopyRun.PipeLog;
                check(fallback ? CopyRun.NativeStreams == 0 :
                    CopyRun.NativeStreams == 2 && log[0].Capacity == 1 << 20 && log[1].Capacity == 4 << 20,
                    "large worker buffer sizes follow each source, fallback " + fallback);
                if (!fallback) check(log[0].ReadMode == "read-ahead" && log[1].ReadMode == "direct",
                    "the same worker reports each source mode separately");
                check(Success(r) && r.Files == 2 && files.All(f => Core.Organize.OrganizeRun.SameContents(
                    f, Path.Combine(to, Path.GetFileName(f)), CancellationToken.None)) &&
                    File.ReadAllBytes(Path.Combine(to, Path.GetFileName(files[0])) + ":extra").SequenceEqual(longStream),
                    "buffer growth preserves file data and named streams, fallback " + fallback);
            }
            finally { CopyRun.PipeLog = null; CopyRun.AfterWriteForTests = null; }
        }
        int verifiedBlocks = 0;
        CopyRun.AfterWriteForTests = (h, at, n) =>
        {
            if (n == (2 << 20)) Interlocked.Increment(ref verifiedBlocks);
        };
        try { r = Run(CancellationToken.None, verify: true, prepared: true); }
        finally { CopyRun.AfterWriteForTests = null; }
        check(Success(r) && r.Verified && r.Files == 2 && r.Checked == r.Bytes + longStream.Length + 150 &&
            verifiedBlocks == 16 + 16 + 1 &&
            files.All(f => Core.Organize.OrganizeRun.SameContents(f, Path.Combine(to, Path.GetFileName(f)), CancellationToken.None)) &&
            File.ReadAllBytes(Path.Combine(to, Path.GetFileName(files[0])) + ":extra").SequenceEqual(longStream) &&
            Enumerable.Range(0, 150).All(i => File.ReadAllBytes(many + Extra(i)).SequenceEqual(new byte[] { (byte)i })),
            "verified paired reads cover both files, the partial block and every named stream");
        check(r.StreamBytes == longStream.Length + 150 && VerifiedBytesMatch(r) &&
            !VerifiedBytesMatch(new CopyResult { Bytes = r.Bytes, StreamBytes = r.StreamBytes, Checked = r.Checked - 1 }) &&
            !VerifiedBytesMatch(new CopyResult { Bytes = r.Bytes, StreamBytes = r.StreamBytes, Checked = r.Checked + 1 }),
            "a verified selection must account for exactly the primary and named stream bytes");
        foreach (string path in files) File.WriteAllText(Path.Combine(to, Path.GetFileName(path)), "keep");
        // The full length of an unfinished file is never evidence that it was copied.
        using (var cancel = new CancellationTokenSource())
        {
            var selected = CopyPlan.Make(files, to, CopyClash.Replace, 4, CancellationToken.None);
            CopyRun.AfterWriteForTests = (h, at, n) =>
            {
                if (at == 0 && CopyNative.HasLength(h, 32 << 20)) cancel.Cancel();
            };
            try { r = CopyRun.Run(selected, new CopyOptions { ForceColdSource = true, NoSpread = true }, cancel.Token); }
            finally { CopyRun.AfterWriteForTests = null; }
            check(r.Stopped && r.Files == 0 && Directory.GetFiles(to).Length == 5 &&
                files.All(f => File.ReadAllText(Path.Combine(to, Path.GetFileName(f))) == "keep"),
                "stopping a pre-sized transfer leaves both old files and removes unfinished files");
        }
        // At 8 MiB both buffer slots have turned over even with 4 MiB direct reads.
        foreach (var (prepared, after) in new[] { (false, 0), (true, 0), (false, 8 << 20) })
        {
            using var cancel = new CancellationTokenSource();
            CopyRun.AfterWriteForTests = (h, at, n) => { if (at >= after) cancel.Cancel(); };
            try { r = Run(cancel.Token, prepared: prepared); }
            finally { CopyRun.AfterWriteForTests = null; }
            check(r.Stopped && r.Files == 0 && Directory.GetFiles(to).Length == 5 &&
                files.All(f => File.ReadAllText(Path.Combine(to, Path.GetFileName(f))) == "keep"),
                $"Stop drains both reader threads and preserves the old destinations, prepared={prepared}, offset={after}");
        }
        // Exercise the sustained pipeline with one exact final block and a seven-byte tail.
        var block = new byte[1 << 20];
        foreach (string path in files)
        {
            using var output = new FileStream(path, FileMode.Append, FileAccess.Write);
            for (int i = 0; i < 224; ++i)
            {
                random.NextBytes(block);
                output.Write(block);
            }
        }
        using var stop = new CancellationTokenSource();
        CopyRun.AfterWriteForTests = (h, at, n) => stop.Cancel();
        try { r = Run(stop.Token, prepared: true); }
        finally { CopyRun.AfterWriteForTests = null; }
        check(r.Stopped && r.Files == 0 && Directory.GetFiles(to).Length == 5 &&
            files.All(f => File.ReadAllText(Path.Combine(to, Path.GetFileName(f))) == "keep"),
            "stopping the sustained pipeline preserves both destinations and removes partials");
        // An outstanding mapping or source handle must not interfere with exclusive access.
        foreach (string path in files)
        {
            using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        int sustained = 0;
        CopyRun.AfterWriteForTests = (h, at, n) =>
        {
            if (n == CopyRun.LargeChunk) Interlocked.Increment(ref sustained);
        };
        try { r = Run(CancellationToken.None, prepared: true); }
        finally { CopyRun.AfterWriteForTests = null; }
        check(Success(r) && !r.Verified && r.Files == 2 && sustained == 128 &&
            files.All(f => Core.Organize.OrganizeRun.SameContents(f, Path.Combine(to, Path.GetFileName(f)), CancellationToken.None)) &&
            File.ReadAllBytes(Path.Combine(to, Path.GetFileName(files[0])) + ":extra").SequenceEqual(longStream),
            "the sustained pipeline preserves each block, the last bytes and the extra stream after cancellation");
        // Count the actual successful full flushes. A failed request must not publish either file.
        string together = NewFolder(Path.Combine(root, "pipe-together"));
        CopyRun.NativeFlushed = 0;
        r = CopyRun.Run(CopyPlan.Make(files, together, CopyClash.Skip, 4, CancellationToken.None), new CopyOptions(), CancellationToken.None);
        check(Success(r) && r.Files == 2 && CopyRun.NativeFlushed == 2 &&
            files.All(f => Core.Organize.OrganizeRun.SameContents(f, Path.Combine(together, Path.GetFileName(f)), CancellationToken.None)),
            $"both large files are flushed before publication, {CopyRun.NativeFlushed} successful requests");
        CopyRun.NativeFlushed = 0;
        string unsafeFolder = NewFolder(Path.Combine(root, "pipe-unsafe"));
        r = CopyRun.Run(CopyPlan.Make(files, unsafeFolder, CopyClash.Skip, 4, CancellationToken.None),
            new CopyOptions { FailFlush = true }, CancellationToken.None);
        check(r.Failed == 2 && r.Files == 0 && CopyRun.NativeFlushed == 0 &&
            !Directory.EnumerateFileSystemEntries(unsafeFolder).Any() && files.All(File.Exists),
            "large files the drive could not make safe are not named, and nothing of them stays");
        Quiet(root, check);
        Spreading(root, check);
        StaysQuick(root, check);
        Handed(root, check);
        AlreadyGoing(root, check);
        PastingBeside(root, check);
        VerifyWhileWritten(root, check);
        PickingRows(root, check);
        ClosingAll(root, check);
        AutoVerifying(root, check);
    }

    // A paste of items that another transfer is taking to the same folder, for real: that one runs in a program of its
    // own, its window in the list on a desktop of its own (PasteAlreadyCheck), and this one comes while it copies and
    // again once it shows its report (AlreadyStep).
    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern unsafe int PasteAlreadyCheck(string exe, char* command, string desktop, delegate* unmanaged<int, int, int> step);
    static string[] alreadyItems;
    static string alreadyInto, alreadyExtra;

    static unsafe void AlreadyGoing(string root, Action<bool, string> check)
    {
        string folder = NewFolder(Path.Combine(root, "already"));
        string from = Directory.CreateDirectory(Path.Combine(folder, "from")).FullName;
        alreadyInto = Directory.CreateDirectory(Path.Combine(folder, "to", "also")).FullName;
        var bytes = new byte[64 << 10];
        for (int i = 0; i < 24; i++) File.WriteAllBytes(Path.Combine(from, "clip " + i.ToString("00", CultureInfo.InvariantCulture) + ".mov"), bytes);
        alreadyItems = Directory.GetFileSystemEntries(from).Select(path => ShellIntegration.TransferPath(path)).ToArray();
        alreadyExtra = Path.Combine(folder, "extra.txt");
        string exe = Environment.ProcessPath;
        string command = $"\"{exe}\" --bench-paste \"{alreadyInto}\" --entries --in-list --report --window-now --threads 1 --slow";
        fixed (char* line = (command + '\0').ToCharArray())
            check(PasteAlreadyCheck(exe, line, Desktop, &AlreadyStep) == 1 &&
                Directory.GetFiles(alreadyInto).Length == alreadyItems.Length,
                "a paste of items another transfer is taking to the same folder adds nothing and picks that transfer in the list; " +
                "with one more item only that one is left; once that transfer has ended, the same paste is an ordinary one");
    }

    // Verify, clicked on a copy that finished early while its write check still holds the copy (a large file on a hard
    // drive, for seconds): the check waits for the drive and passes, for real, in a program of its own.
    static void VerifyWhileWritten(string root, Action<bool, string> check)
    {
        string folder = NewFolder(Path.Combine(root, "written"));
        string from = Directory.CreateDirectory(Path.Combine(folder, "from")).FullName;
        string into = Directory.CreateDirectory(Path.Combine(folder, "to", "also")).FullName;
        var bytes = new byte[(int)CopyRun.LargeFrom + (3 << 20)];
        new Random(111).NextBytes(bytes);
        File.WriteAllBytes(Path.Combine(from, "Holiday video.mov"), bytes);
        var start = new ProcessStartInfo(Environment.ProcessPath,
            $"--bench-paste \"{into}\" --entries --name-at-once --verify-later --slow-write-check 3000")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
        using var child = Process.Start(start);
        var said = child.StandardError.ReadToEndAsync();
        bool ended = child.WaitForExit(120000);
        if (!ended) child.Kill();
        string why = ended ? said.Result.Trim() : "it did not end within two minutes";
        check(ended && child.ExitCode == 0, "Verify clicked while the write check of a copy that finished early still holds it waits " +
            "for the drive, and passes" + (why.Length > 0 ? "; " + why.ReplaceLineEndings(" ") : ""));
    }

    // A file pasted into its own folder while a paste of it there copies, for real, in programs of their own on a desktop of
    // their own (PasteListCheck): the second makes the next numbered copy at once, as File Explorer does, and does not
    // wait for the first's turn on the drive, which pastes into other folders on it do (PickingRows).
    static string besideFolder, besideReport;

    static unsafe void PastingBeside(string root, Action<bool, string> check)
    {
        besideFolder = Directory.CreateDirectory(Path.Combine(NewFolder(Path.Combine(root, "beside")), "to", "also")).FullName;
        using (var file = File.Create(Path.Combine(besideFolder, "Holiday video.mov"))) file.SetLength(256L << 20);
        string exe = Environment.ProcessPath, line = $"\"{exe}\" --bench-paste \"{besideFolder}\" --taken --beside \"Holiday video.mov\" --in-list --report --window-now";
        string commands = line + " --slow 300\n" + line + "\0";
        int[] stages = { 3, 5 };
        besideReport = "";
        int passed;
        fixed (char* lines = commands.ToCharArray())
        fixed (int* at = stages)
            passed = PasteListCheck(exe, lines, at, 2, Desktop, &BesideStep);
        check(passed == 1, "a file pasted into its own folder while a paste of it there still copies makes the next numbered copy at once, " +
            "without waiting for that one's turn on the drive" + besideReport);
    }

    [UnmanagedCallersOnly]
    static unsafe int BesideStep(IntPtr* panels, uint* programs, IntPtr* processes, int count)
    {
        long first = (long)User.GetPropW(panels[0], "SpaceTide.Stage.1"), second = (long)User.GetPropW(panels[1], "SpaceTide.Stage.1");
        bool open = User.WaitForMultipleObjects(1, new[] { processes[0] }, true, 0) != 0;
        var names = Directory.GetFiles(besideFolder).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        // (the first, still copying, writes under a name of its own until it is done: the copy made meanwhile is the
        // only numbered one, and whole)
        var made = names.Where(name => name.StartsWith("Holiday video (", StringComparison.Ordinal) && name.EndsWith(").mov", StringComparison.Ordinal)).ToArray();
        bool whole = made.Length == 1 && new FileInfo(Path.Combine(besideFolder, made[0])).Length == 256L << 20;
        besideReport = $"; stages {first},{second} (3 copying, 5 done), the first {(open ? "still open" : "ended")}; files: {string.Join(", ", names)}";
        return open && first == 3 && second == 5 && whole && names.Contains("Holiday video.mov") ? 1 : 0;
    }

    // 1: the other transfer, of the program `program`, copies; 2: it shows its report.
    [UnmanagedCallersOnly]
    static int AlreadyStep(int step, int program)
    {
        try
        {
            var rest = OnTheirWay.Rest(alreadyItems, alreadyInto, out var by);
            if (step == 2) return rest == alreadyItems && by.Program == 0 ? 1 : 0;
            var more = OnTheirWay.Rest(alreadyItems.Append(alreadyExtra).ToArray(), alreadyInto, out var also);
            return rest.Length == 0 && by.Program == program && more.Length == 1 && more[0] == alreadyExtra &&
                also.Program == program && PasteTakeOver(program, 0) == 1 ? 1 : 0;
        }
        catch { return 0; }
    }

    // Several transfers in one list on a desktop of their own (PasteListCheck): step runs once they are all there.
    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern unsafe int PasteListCheck(string exe, char* commands, int* stages, int count, string desktop,
        delegate* unmanaged<IntPtr*, uint*, IntPtr*, int, int> step);

    // Transfers in one list, each copying one file of `sizes[i]` bytes into a folder of its own: their commands, one a line.
    static string ListOfTransfers(string folder, string[] names, long[] sizes, string[] options)
    {
        string exe = Environment.ProcessPath;
        var lines = new string[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            string from = Directory.CreateDirectory(Path.Combine(folder, names[i], "from")).FullName;
            string into = Directory.CreateDirectory(Path.Combine(folder, names[i], "to", "also")).FullName;
            // (a name longer than a row of the list has room for, as many are)
            using (var file = File.Create(Path.Combine(from, names[i] + " - Holiday videos 2025, the whole collection.mov"))) file.SetLength(sizes[i]);
            lines[i] = $"\"{exe}\" --bench-paste \"{into}\" --entries --in-list --report --window-now {options[i]}";
        }
        return string.Join("\n", lines) + '\0';
    }

    // A finished transfer, one that copies and one that waits for its turn on the drive, in one list. Each row is picked in
    // turn, twice round, from the window on screen as a click picks it: that transfer comes on screen in the place and size
    // of the one before, and with its own words from the first moment. One pick, one place, one size.
    static string pickReport;

    static unsafe void PickingRows(string root, Action<bool, string> check)
    {
        string folder = NewFolder(Path.Combine(root, "picking"));
        string commands = ListOfTransfers(folder, new[] { "done", "copying", "waiting" }, new[] { 64L << 10, 768L << 20, 64L << 10 },
            new[] { "", "--slow 300", "" });
        int[] stages = { 5, 3, 6 };
        pickReport = tipReport = "";
        // (the window with its list, and a row's tip, pictured as list.bmp and tip.bmp beside the report: what is made
        // for the checks goes at their end)
        string pictures = Directory.CreateDirectory(Path.Combine(picturesBeside ?? folder, "picking")).FullName;
        string before = Environment.GetEnvironmentVariable("ST_PICTURES");
        int passed;
        Environment.SetEnvironmentVariable("ST_PICTURES", pictures);
        try
        {
            fixed (char* lines = commands.ToCharArray())
            fixed (int* at = stages)
                passed = PasteListCheck(Environment.ProcessPath, lines, at, 3, Desktop, &PickRows);
        }
        finally { Environment.SetEnvironmentVariable("ST_PICTURES", before); }
        check(passed == 1, "picking each row of a finished, a copying and a waiting transfer shows it in the place and size of the one " +
            "on screen before, with its own words from the first moment" + pickReport);
        check(passed == 1 && tipReport.Length == 0 && File.Exists(Path.Combine(pictures, "tip.bmp")),
            "each row of the list of transfers has a tip with its whole name and where it goes, under the row and on the screen" +
            (tipReport.Length > 0 ? tipReport : "; pictures in " + pictures));
    }

    static string tipReport, picturesBeside;

    // What a window says, without the marks that keep its names and figures in one piece in a language read from right to left.
    static string Unmarked(string text) =>
        text.Replace("\u200E", "").Replace("\u200F", "").Replace("\u202A", "").Replace("\u202C", "");

    // The window's X (WM_SYSCOMMAND SC_CLOSE, as Alt+F4 and the taskbar's Close send it) closes the whole list of transfers:
    // with only finished ones at once; with one that copies and two that wait after one question, whose Keep going changes
    // nothing and whose Stop all stops all three as their own Stop does (a move leaves its items where they were) and closes.
    static string closeReport;
    static string[] closeFrom;

    static unsafe void ClosingAll(string root, Action<bool, string> check)
    {
        string folder = NewFolder(Path.Combine(root, "closing"));
        string done = ListOfTransfers(Path.Combine(folder, "finished"), new[] { "one", "two" }, new[] { 64L << 10, 64L << 10 }, new[] { "", "" });
        int[] finished = { 5, 5 };
        closeReport = "";
        int passed;
        fixed (char* lines = done.ToCharArray())
        fixed (int* at = finished)
            passed = PasteListCheck(Environment.ProcessPath, lines, at, 2, Desktop, &CloseFinished);
        check(passed == 1, "the X of a list of finished transfers closes them all at once, with no question" + closeReport);
        string busy = Path.Combine(folder, "busy");
        string under = ListOfTransfers(busy, new[] { "copying", "waiting", "moving" }, new[] { 768L << 20, 64L << 10, 64L << 10 },
            new[] { "--slow 300", "", "--move" });
        closeFrom = new[] { "copying", "waiting", "moving" }.Select(name => Path.Combine(busy, name)).ToArray();
        int[] stages = { 3, 6, 6 };
        closeReport = "";
        fixed (char* lines = under.ToCharArray())
        fixed (int* at = stages)
            passed = PasteListCheck(Environment.ProcessPath, lines, at, 3, Desktop, &CloseBusy);
        check(passed == 1, "the X of a list with one transfer that copies and two that wait asks once; Keep going changes nothing, and " +
            "Stop all stops all three, leaves what was picked where it was (a move too) and closes" + closeReport);
    }

    // Auto verify, clicked in the window of a transfer that copies: it is saved, and every transfer of the list follows. The
    // one that copies and the one that waits are checked once they are copied and say so in their rows (their headings), with
    // nothing clicked; turned off and on again in the one that waits, it is so for both again. A copy that was done
    // before stays as it is until it is turned on in its own window: then it is checked at once.
    static string autoReport;
    static readonly string autoSettings = Path.Combine(AppData.Dir, "settings.ini");

    static unsafe void AutoVerifying(string root, Action<bool, string> check)
    {
        string folder = NewFolder(Path.Combine(root, "auto"));
        string commands = ListOfTransfers(folder, new[] { "done", "copying", "waiting" }, new[] { 64L << 10, 128L << 20, 64L << 10 },
            new[] { "--chosen", "--chosen --slow 60", "--chosen" });
        int[] stages = { 5, 3, 6 };
        autoReport = "";
        string saved = File.Exists(autoSettings) ? File.ReadAllText(autoSettings) : null;
        int passed;
        try
        {
            fixed (char* lines = commands.ToCharArray())
            fixed (int* at = stages)
                passed = PasteListCheck(Environment.ProcessPath, lines, at, 3, Desktop, &AutoVerifyStep);
        }
        finally
        {
            if (saved != null) File.WriteAllText(autoSettings, saved);
            else File.Delete(autoSettings);
        }
        check(passed == 1, "Auto verify, turned on while a transfer copies and another waits, is saved and checks both once they are copied, " +
            "with no click; one that was done before is checked when it is turned on in its own window" + autoReport);
    }

    [UnmanagedCallersOnly]
    static unsafe int AutoVerifyStep(IntPtr* panels, uint* programs, IntPtr* processes, int count)
    {
        var log = new StringBuilder();
        try
        {
            const int Heading = 10, After = 27, Auto = 42;
            bool Ticked(int i, int id) => User.SendMessageW(User.GetDlgItem(panels[i], id), 0xF0, 0, 0) == 1;      // BM_GETCHECK
            void Click(int i, bool on)
            {
                IntPtr box = User.GetDlgItem(panels[i], Auto);
                User.SendMessageW(box, 0xF1, on ? 1 : 0, 0);                                                       // BM_SETCHECK
                User.SendMessageW(panels[i], 0x0111, Auto, box);                                                    // WM_COMMAND, BN_CLICKED
            }
            string Says(int i)
            {
                var text = new char[256];
                fixed (char* at = text) return Unmarked(new string(at, 0, User.GetWindowTextW(User.GetDlgItem(panels[i], Heading), at, 256)));
            }
            bool Saved() => File.Exists(autoSettings) && File.ReadLines(autoSettings).Contains("PasteVerify=True");
            static bool Wait(Func<bool> met, int milliseconds)
            {
                var watch = Stopwatch.StartNew();
                while (!met()) { if (watch.ElapsedMilliseconds > milliseconds) return false; Thread.Sleep(15); }
                return true;
            }
            bool All(bool on) => Ticked(0, Auto) == on && Ticked(1, Auto) == on && Ticked(2, Auto) == on && Ticked(1, After) == on && Ticked(2, After) == on;
            bool ok = true;
            void Need(bool met, string what) { if (!met) { ok = false; log.Append("; ").Append(what); } }
            Need(All(false) && !Saved(), "it was on before it was clicked");
            Click(1, true);
            Need(Wait(() => All(true), 3000) && Saved(), "turned on in one window, not all of the list followed");
            Click(2, false);
            Need(Wait(() => All(false), 3000) && !Saved(), "turned off in another, not all of the list followed");
            Click(2, true);
            Need(Wait(() => All(true), 3000) && Saved(), "turned on again, not all of the list followed");
            long[] at = new long[count];
            bool Ended()
            {
                for (int i = 0; i < count; i++) at[i] = (long)User.GetPropW(panels[i], "SpaceTide.Stage.1");
                return at[1] == 5 && at[2] == 5;
            }
            Need(Wait(Ended, 40000), "they did not end: stages " + string.Join(",", at));
            Need(Says(1) == "Verified" && Says(2) == "Verified", $"they end as \"{Says(1)}\" and \"{Says(2)}\"");
            Need(at[0] == 5 && Says(0) == "Copy complete", $"the one that was done says \"{Says(0)}\"");
            Click(0, false);
            Need(Says(0) == "Copy complete" && !Saved(), "turned off in the one that was done, it did something else");
            Click(0, true);
            Need(Wait(() => Says(0) == "Verified", 10000), $"turned on in the one that was done, it says \"{Says(0)}\"");
            autoReport = log.ToString();
            return ok ? 1 : 0;
        }
        catch (Exception ex)
        {
            autoReport = log + "; " + ex.Message;
            return 0;
        }
    }

    // The question a window asks, if it asks one now: a window of that program it owns.
    static IntPtr Question(IntPtr panel)
    {
        for (IntPtr at = User.FindWindowExW(IntPtr.Zero, IntPtr.Zero, "#32770", null); at != IntPtr.Zero; at = User.FindWindowExW(IntPtr.Zero, at, "#32770", null))
            if (User.GetWindow(at, 4) == panel && User.IsWindowVisible(at)) return at;
        return IntPtr.Zero;
    }

    static unsafe int ShownOf(IntPtr* panels, int count)
    {
        for (int i = 0; i < count; i++) if (User.IsWindowVisible(panels[i])) return i;
        return -1;
    }

    static unsafe bool Gone(IntPtr* processes, int count, int milliseconds)
    {
        var handles = new IntPtr[count];
        for (int i = 0; i < count; i++) handles[i] = processes[i];
        return User.WaitForMultipleObjects((uint)count, handles, true, (uint)milliseconds) < (uint)count;
    }

    [UnmanagedCallersOnly]
    static unsafe int CloseFinished(IntPtr* panels, uint* programs, IntPtr* processes, int count)
    {
        int shown = ShownOf(panels, count);
        if (shown < 0) { closeReport = "; none on screen"; return 0; }
        User.PostMessageW(panels[shown], 0x0112, 0xF060, 0);      // WM_SYSCOMMAND, SC_CLOSE
        bool asked = false;
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 8000 && !Gone(processes, count, 10))
            for (int i = 0; i < count; i++) asked |= Question(panels[i]) != IntPtr.Zero;
        bool gone = Gone(processes, count, 0);
        closeReport = $"; {(gone ? "all gone" : "not all gone")} after {watch.ElapsedMilliseconds} ms{(asked ? ", with a question" : "")}";
        return gone && !asked ? 1 : 0;
    }

    [UnmanagedCallersOnly]
    static unsafe int CloseBusy(IntPtr* panels, uint* programs, IntPtr* processes, int count)
    {
        var log = new StringBuilder();
        try
        {
            int shown = ShownOf(panels, count);
            if (shown < 0) { closeReport = "; none on screen"; return 0; }
            IntPtr panel = panels[shown];
            User.GetWindowRect(panel, out var before);
            IntPtr Ask()
            {
                User.PostMessageW(panel, 0x0112, 0xF060, 0);
                var wait = Stopwatch.StartNew();
                IntPtr found = IntPtr.Zero;
                while (wait.ElapsedMilliseconds < 5000 && (found = Question(panel)) == IntPtr.Zero) Thread.Sleep(10);
                return found;
            }
            string Words(IntPtr window, int id)
            {
                var text = new char[256];
                fixed (char* at = text) return Unmarked(new string(at, 0, User.GetWindowTextW(User.GetDlgItem(window, id), at, 256)));
            }
            IntPtr question = Ask();
            int asked = 0;
            for (int i = 0; i < count; i++) asked += Question(panels[i]) != IntPtr.Zero ? 1 : 0;
            log.Append($"; asked by {asked} window(s): \"{Words(question, 101)}\" [{Words(question, 2)}] [{Words(question, 0x7001)}]");
            bool ok = question != IntPtr.Zero && asked == 1 && Words(question, 101) == "Stop all transfers?" &&
                Words(question, 2) == "Keep going" && Words(question, 0x7001) == "Stop all";
            // Keep going: the question goes, and nothing else changes.
            User.PostMessageW(question, 0x0111, 2, 0);                  // WM_COMMAND, IDCANCEL
            Thread.Sleep(600);
            User.GetWindowRect(panel, out var after);
            long[] stages = new long[count];
            for (int i = 0; i < count; i++) stages[i] = (long)User.GetPropW(panels[i], "SpaceTide.Stage.1");
            bool kept = Question(panel) == IntPtr.Zero && !Gone(processes, 1, 0) && User.IsWindowVisible(panel) &&
                after.Left == before.Left && after.Top == before.Top && after.Right == before.Right && after.Bottom == before.Bottom &&
                stages[0] == 3 && stages[1] == 6 && stages[2] == 6;
            for (int i = 0; i < count; i++) kept &= User.WaitForMultipleObjects(1, new[] { processes[i] }, true, 0) != 0;
            log.Append($"; after Keep going {(kept ? "all as before" : "changed")}, stages {string.Join(",", stages)}");
            ok &= kept;
            // Stop all: every one of them stops and goes.
            question = Ask();
            if (question == IntPtr.Zero) { log.Append("; no question the second time"); ok = false; }
            else User.PostMessageW(question, 0x0111, 0x7001, 0);
            var watch = Stopwatch.StartNew();
            bool gone = Gone(processes, count, 20000);
            log.Append($"; after Stop all {(gone ? "all gone" : "not all gone")} in {watch.ElapsedMilliseconds} ms");
            ok &= gone;
            // What was picked is where it was, whole, and nothing half copied is left at the destination.
            foreach (string from in closeFrom)
            {
                string source = Directory.GetFiles(Path.Combine(from, "from")).FirstOrDefault();
                string[] there = Directory.GetFiles(Path.Combine(from, "to", "also"));
                bool whole = source != null && there.All(copy => new FileInfo(copy).Length == new FileInfo(source).Length);
                if (!whole) log.Append($"; {Path.GetFileName(from)}: {(source == null ? "its item is gone" : "a part of a file is left")}");
                ok &= whole;
            }
            closeReport = log.ToString();
            return ok ? 1 : 0;
        }
        catch (Exception ex)
        {
            closeReport = log + "; " + ex.Message;
            return 0;
        }
    }

    // Each row's tip, from the window on screen: its whole name and where it goes, under (or over) the row, on the screen.
    static unsafe bool Tips(IntPtr panel, IntPtr list, int count)
    {
        var report = new StringBuilder();
        string Text(IntPtr window, int id = 0)
        {
            var text = new char[1024];
            IntPtr of = id == 0 ? window : User.GetDlgItem(window, id);
            fixed (char* at = text) return Unmarked(new string(at, 0, User.GetWindowTextW(of, at, 1024)));
        }
        for (int row = 0; row < count; row++)
        {
            IntPtr owner = User.SendMessageW(list, 0x199, (nint)row, 0);   // LB_GETITEMDATA
            if (User.SendMessageW(panel, 0x8008, (nint)row, 0) != 1) { report.Append($"; row {row + 1} showed no tip"); continue; }
            IntPtr tip = IntPtr.Zero;
            for (IntPtr at = User.FindWindowExW(IntPtr.Zero, IntPtr.Zero, "SpaceTide.Tip", null); at != IntPtr.Zero && tip == IntPtr.Zero;
                at = User.FindWindowExW(IntPtr.Zero, at, "SpaceTide.Tip", null))
                if (User.GetWindow(at, 4) == panel) tip = at;                  // GW_OWNER
            string name = Text(owner, 25), where = Text(owner, 26);
            int gap = name.IndexOf("   ", StringComparison.Ordinal);
            if (gap >= 0) name = name.Remove(gap + 1, 2);
            string said = tip == IntPtr.Zero ? null : Text(tip);
            if (said != name + "\r\n" + where || !Path.IsPathFullyQualified(where) || where.Contains('\u2026') || name.Contains('\u2026')) report.Append($"; row {row + 1}'s tip says \"{said}\", not \"{name}\" and \"{where}\"");
            User.GetWindowRect(tip, out var box);
            User.GetWindowRect(list, out var side);
            var screen = new User.MonitorInfo { Size = 40 };
            if (!User.GetMonitorInfoW(User.MonitorFromWindow(panel, 2), ref screen) ||
                (Region.TextsFromRight ? box.Right > side.Right : box.Left < side.Left) || box.Left < screen.Work.Left ||
                box.Right > screen.Work.Right || box.Top < screen.Work.Top || box.Bottom > screen.Work.Bottom || box.Right - box.Left < 40)
                report.Append($"; row {row + 1}'s tip lies at {box.Left},{box.Top} {box.Right - box.Left}x{box.Bottom - box.Top}, the list at {side.Left},{side.Top}");
        }
        tipReport = report.ToString();
        return tipReport.Length == 0;
    }

    [UnmanagedCallersOnly]
    static unsafe int PickRows(IntPtr* panels, uint* programs, IntPtr* processes, int count)
    {
        var log = new StringBuilder();
        try
        {
            int Shown()
            {
                for (int i = 0; i < count; i++) if (User.IsWindowVisible(panels[i])) return i;
                return -1;
            }
            string Words(IntPtr panel)
            {
                var text = new char[128];
                fixed (char* at = text) return new string(at, 0, User.GetWindowTextW(User.GetDlgItem(panel, 2), at, 128));
            }
            // (the one on screen lists them all)
            var wait = Stopwatch.StartNew();
            IntPtr List(IntPtr panel) => User.FindWindowExW(panel, IntPtr.Zero, "ListBox", null);
            while (wait.ElapsedMilliseconds < 10000 &&
                !(Shown() is int on && on >= 0 && User.IsWindowVisible(List(panels[on])) && User.SendMessageW(List(panels[on]), 0x18B, 0, 0) == count))
                Thread.Sleep(20);
            bool ok = wait.ElapsedMilliseconds < 10000;
            if (!ok) log.Append("; the list never showed all three");
            for (int round = 0; ok && round < 2 * count; round++)
            {
                int shown = Shown();
                if (shown < 0) { log.Append("; none on screen"); ok = false; break; }
                IntPtr from = panels[shown], to = panels[(shown + 1) % count], list = List(from);
                int row = -1, rows = (int)User.SendMessageW(list, 0x18B, 0, 0);            // LB_GETCOUNT
                for (int i = 0; i < rows; i++) if (User.SendMessageW(list, 0x199, (nint)i, 0) == to) row = i;   // LB_GETITEMDATA
                User.GetWindowRect(from, out var before);
                string words = Words(to);
                User.SendMessageW(list, 0x186, (nint)row, 0);                               // LB_SETCURSEL
                User.SendMessageW(from, 0x111, (nint)((1 << 16) | User.GetDlgCtrlID(list)), list);   // WM_COMMAND, LBN_SELCHANGE
                int looks = 0, elsewhere = 0, otherWords = 0;
                long settled = -1;
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 3000)
                {
                    if (User.IsWindowVisible(to))
                    {
                        looks++;
                        User.GetWindowRect(to, out var now);
                        if (now.Left != before.Left || now.Top != before.Top || now.Right != before.Right || now.Bottom != before.Bottom) elsewhere++;
                        if (Words(to) != words) otherWords++;
                        if (!User.IsWindowVisible(from))
                        {
                            if (settled < 0) settled = watch.ElapsedMilliseconds;
                            else if (watch.ElapsedMilliseconds - settled > 150) break;
                        }
                    }
                    Thread.Yield();
                }
                ok = settled >= 0 && elsewhere == 0 && otherWords == 0 && looks > 0;
                log.Append($"; pick {round + 1}: {looks} looks, {elsewhere} in another place or size, {otherWords} with other words" +
                    (settled < 0 ? ", never on screen alone" : $", alone on screen after {settled} ms") +
                    $" at {before.Left},{before.Top} {before.Right - before.Left}x{before.Bottom - before.Top}");
            }
            for (int i = 0; i < count; i++) log.Append(i == 0 ? "; stages at the end " : ",").Append((long)User.GetPropW(panels[i], "SpaceTide.Stage.1"));
            if (ok && Shown() is int seen && seen >= 0) Tips(panels[seen], List(panels[seen]), count);
            pickReport = log.ToString();
            return ok ? 1 : 0;
        }
        catch (Exception ex)
        {
            pickReport = log + "; " + ex.Message;
            return 0;
        }
    }

    static unsafe class User
    {
        internal struct Rect { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern IntPtr GetDlgItem(IntPtr window, int id);
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern int GetDlgCtrlID(IntPtr window);
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern nint SendMessageW(IntPtr window, uint message, nint w, nint l);
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern int GetWindowTextW(IntPtr window, char* text, int length);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] internal static extern IntPtr GetPropW(IntPtr window, string name);
        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string type, string title);
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern bool PostMessageW(IntPtr window, uint message, nint w, nint l);
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern IntPtr GetWindow(IntPtr window, uint relation);
        [DllImport("kernel32.dll", ExactSpelling = true)]
        internal static extern uint WaitForMultipleObjects(uint count, IntPtr[] handles, bool all, uint milliseconds);
        internal struct MonitorInfo { internal int Size; internal Rect Whole, Work; internal uint Flags; }
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll", ExactSpelling = true)] internal static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
    }

    // What a file manager hands over: copy or move, items or lists of them, the folder, and the one option.
    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern unsafe int PasteStartupCheck(string exe, char* command, string desktop);

    static unsafe void Handed(string root, Action<bool, string> check)
    {
        string folder = NewFolder(Path.Combine(root, "handed"));
        string a = Path.Combine(folder, "a.txt"), b = Path.Combine(folder, "b \u00e9\u4e2d.txt"), target = Path.Combine(folder, "to");
        string text = a + "\r\n\r\n  \"" + b + "\"  \r\n";
        string List(string name, byte[] bytes) { string path = Path.Combine(folder, name); File.WriteAllBytes(path, bytes); return path; }
        var utf8 = new System.Text.UTF8Encoding(false);
        string[] lists =
        {
            List("utf8.txt", utf8.GetBytes(text)),
            List("utf8-mark.txt", new byte[] { 0xEF, 0xBB, 0xBF }.Concat(utf8.GetBytes(text)).ToArray()),
            List("utf16-mark.txt", new byte[] { 0xFF, 0xFE }.Concat(System.Text.Encoding.Unicode.GetBytes(text)).ToArray()),
            List("utf16.txt", System.Text.Encoding.Unicode.GetBytes(text)),
        };
        bool all = true;
        foreach (string list in lists)
            all &= Handed(new[] { "copy", "*" + list, target }, out bool cut, out string[] items, out string to, out bool older) &&
                !cut && !older && to == target && items.Length == 2 && items[0] == a && items[1] == b;
        check(all, "a handed list is read as UTF-8 or UTF-16, with or without a mark, with blank lines and quoted paths");
        // This PC's own character set: bytes that are no UTF-8 are read with it, and plain letters stay as they are.
        string plain = Path.Combine(folder, "caf") + "\r\n";
        var own = System.Text.Encoding.ASCII.GetBytes(plain).ToList();
        own.Insert(own.Count - 2, 0xE9);
        check(Handed(new[] { "copy", "*" + List("own.txt", own.ToArray()), target }, out _, out var ownItems, out _, out _) &&
            ownItems.Length == 1 && ownItems[0].Length == plain.Length - 1 && ownItems[0].StartsWith(Path.Combine(folder, "caf"), StringComparison.Ordinal),
            "a handed list in this PC's own character set is read");
        var request = new[] { "MOVE", a, "*" + lists[0], b, target, "/overwriteolder" };
        check(Handed(request, out bool moved, out var mixed, out string folderTo, out bool replace) &&
            moved && replace && mixed.Length == 4 && mixed[0] == a && mixed[3] == b && folderTo == target &&
            HandedTarget(request) == 4 && HandedTarget(new[] { "copy", a, target, "/Unknown" }) == -1,
            "handed items and lists together, a move, and the option to replace older files");
        check(!Handed(new[] { "copy", a, target, "/Unknown" }, out _, out _, out _, out _) &&
            !Handed(new[] { "copy", target }, out _, out _, out _, out _) &&
            !Handed(new[] { "copy", "relative.txt", target }, out _, out _, out _, out _) &&
            !Handed(new[] { "copy", a, "relative" }, out _, out _, out _, out _) &&
            !Handed(new[] { "copy", Path.GetPathRoot(a), target }, out _, out _, out _, out _) &&
            !Handed(new[] { "copy", "*" + List("relative.txt", utf8.GetBytes(a + "\nnext.txt\n")), target }, out _, out _, out _, out _) &&
            !Handed(new[] { "copy", "*" + List("empty.txt", new byte[0]), target }, out _, out _, out _, out _) &&
            Handed(new[] { "copy", a, Path.GetPathRoot(a) }, out _, out _, out string drive, out _) && drive == Path.GetPathRoot(a),
            "a handed request with an unknown option, no item, a path that is not full or a whole drive as an item copies nothing");
        // Parse only. Even with one good item already supplied, a damaged list cannot start a partial move.
        bool Refused(string name, byte[] bytes)
        {
            string list = List(name, bytes);
            try
            {
                return !Handed(new[] { "move", a, "*" + list, target }, out _, out var items, out _, out _) && items == null;
            }
            catch (DecoderFallbackException) { return true; }
        }
        string stem = Path.Combine(folder, "another");
        check(Refused("bad-8.txt", new UTF8Encoding(true).GetPreamble().Concat(utf8.GetBytes(stem)).Append((byte)0xFF).ToArray()) &&
            Refused("bad-16.txt", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(stem)).Concat(new byte[] { 0, 0xD8 }).ToArray()) &&
            Refused("bad-be.txt", Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(stem)).Append((byte)0).ToArray()),
            "malformed marked text cannot select a different name with a replacement character");
        check(Refused("unquoted.txt", utf8.GetBytes("\"" + a + "\r\n")) &&
            Refused("stray-quote.txt", utf8.GetBytes(a + "\"\r\n")) &&
            Refused("blank.txt", utf8.GetBytes(" \r\n\r\n")),
            "unbalanced quotes or a list without a path reject the whole selection");
        bool unreadable = false;
        try { Handed(new[] { "copy", "*" + Path.Combine(folder, "missing.txt"), target }, out _, out _, out _, out _); }
        catch (IOException) { unreadable = true; }
        check(unreadable, "a handed list that cannot be read is told, and nothing is copied");
        string exe = Environment.ProcessPath;
        string missing = Path.Combine(folder, "missing.txt");
        string command = $"\"{exe}\" copy \"*{missing}\" \"{target}\"";
        fixed (char* line = (command + '\0').ToCharArray())
            check(unreadable && PasteStartupCheck(exe, line, Desktop) == 1 &&
                !Directory.Exists(target), "an unreadable selection reports the error without activating or creating a destination");
    }

    static unsafe void CheckEquality(Action<bool, string> check)
    {
        CopyNative.UsedWideCompare = false;
        byte* a = stackalloc byte[1100];
        byte* b = stackalloc byte[1100];
        bool equal = true;
        for (int i = 0; i < 1100; i++) a[i] = b[i] = (byte)(i * 37);
        for (int n = 0; n <= 1024; n++)
        {
            int offset = n & 63;
            equal &= CopyNative.Same(a + offset, b + offset, n);
            for (int k = 0; k < n; k++)
            {
                b[k + offset] ^= 0x80;
                equal &= !CopyNative.Same(a + offset, b + offset, n);
                b[k + offset] ^= 0x80;
            }
        }
        check(equal, "equality covers every differing position, unaligned starts and tails up to 1 KiB");
        bool wide = Core.Duplicates.ContentHash.Hardware.Width >= 512;
        check(CopyNative.UsedWideCompare == wide, wide ? "verification used the AVX-512 comparison" :
            "verification used the portable comparison on this processor");
    }

    static string NewFolder(string path)
    {
        string full = Path.GetFullPath(path);
        if (Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any())
            throw new IOException("Choose an empty folder.");
        Directory.CreateDirectory(full);
        return full;
    }
}
#endif
