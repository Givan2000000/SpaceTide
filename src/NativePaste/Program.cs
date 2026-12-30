using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.UI;
using Spacetide.UI.Views;
using static Spacetide.UI.Words;

namespace Spacetide;

// One invocation, one immutable clipboard selection. All callbacks run on the dialog thread.
internal static unsafe partial class App
{
    static string[] sources;
    static string destination;
    static bool move;
    static readonly CopyReadAhead ahead = new();
    static readonly WorkPause pause = new();
    static readonly ProgressEstimate eta = new(window: 10);
    static readonly CopyStatus.Recent speed = new();
    static readonly Stopwatch watch = new();
    static CancellationTokenSource stop;
    static Task<CopyResult> work;
    static CopyPlan plan;
    static volatile PasteQueue queue;
    static bool showingQueue;
    static CopyProgress progress;
    static long listed, size;
    static int exitCode = 1;
    static bool finished;
    // A copy done and not checked, while its window offers Verify (CopyResult.CheckLater), and how long it took. While
    // rechecking, its copies are checked: from its Verify to its new end.
    static CopyResult checkable;
    static TimeSpan copyTook;
    static bool rechecking;
    static string startupError;
    // A paste copies at once. settings.ini can have it ask first instead (PasteAsks), and for one that
    // copies at once: check each copy (PasteVerify), keep the window open with the report when the copy did all it
    // was asked (PasteReport, which the window's check box sets) and name a large copy without waiting for the
    // drive (PasteNameAtOnce). The developer build also sets them for a timed run.
    static bool ask, pasteVerify, pasteReport, pasteAtOnce, handed;
    // The explicit file-manager /OverwriteOlder switch keeps its original semantics.
    // Only the one-shot replacement choice in the Explorer chooser bypasses review.
    static bool replaceOlder, reviewNames, applyToAll, replaceApproved;
    static long replaced;
    // How long a started paste copies before its window is built, in milliseconds, unless it ends
    // sooner. A copy that is done within a tenth of a second has no progress to show, only its report.
    static int windowAfter = 100;

    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteClipboard(delegate* unmanaged<char*, int, int> add);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteDialog(delegate* unmanaged<int, int, char*, int> dispatch, int cut, int test);
    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode, EntryPoint = "PasteText")]
    static extern void SetText(int id, string text);
    // (in a language read from right to left its names and figures keep together; the folder to type, 5, is read back as it is)
    static void PasteText(int id, string text) => SetText(id, id == 5 ? text : TextRuns.Embedded(text));
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern void PasteFiles(int count, delegate* unmanaged<int, char*, int, int> read);
    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern void PasteFilesNow(int current, float* points, int count, string axes);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteKinds(delegate* unmanaged<byte*, nuint, int, int> count, int items);
    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern int PasteQuestion(string text, string title, delegate* unmanaged<IntPtr, IntPtr, int> review, IntPtr state);
    [DllImport("PasteWindow", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern void PastePhase(int phase, int percent, string share);
    static void PastePhase(int phase, int percent) =>
        PastePhase(phase, percent, percent < 0 ? "" : Format.Percent(percent / 100.0, 0));
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern void PasteCompleted();
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteOpen(delegate* unmanaged<int, int, char*, int> dispatch, int cut, int test, int wait);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteJoin();
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteQuiet();
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern void PasteProblem(int on);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteTakeOver(int program, int front);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int MessageBoxW(IntPtr parent, string message, string caption, uint flags);
    [DllImport("kernel32.dll")]
    static extern bool TerminateProcess(IntPtr process, int code);

    // A paste that has ended has nothing left to do or to save: every file it wrote is closed, cleaned up
    // or published, and it keeps no setting. The program ends here and now, without unloading the window
    // system piece by piece first, which takes a millisecond or two and changes nothing.
    static void Quit(int code, bool window = false)
    {
        // A copy that finished early has its files sent to the drive first (WriteCheck). When the window goes, it goes
        // now, and the program ends at the end of Main, once they are there.
        if (window && (passedOn != IntPtr.Zero || checks.Exists(check => !check.IsCompleted))) return;
        TellUnwritten();
#if TESTS
        if (Unattended) WriteTiming();
        if (tell != null) Tell();
#endif
        Mark(19);
        TerminateProcess(new IntPtr(-1), code);
    }

    // The write checks of the copies that finished early, and what the drive refused, said once the window is gone.
    static readonly List<Task<List<string>>> checks = new();
    static void TellUnwritten()
    {
        var failed = new List<string>();
        foreach (var check in checks)
        {
            try { failed.AddRange(check.GetAwaiter().GetResult()); }
            catch { }
        }
        checks.Clear();
        if (failed.Count == 0) return;
        Language();
        var (summary, details) = CopyStatus.Unwritten(failed);
#if TESTS
        if (Unattended) { Console.Error.WriteLine(summary + "\n" + details); return; }
#endif
        const uint MB_ICONWARNING = 0x30, MB_SETFOREGROUND = 0x10000;
        MessageBoxW(IntPtr.Zero, TextRuns.Boxed(Plain(details).ReplaceLineEndings("\r\n")), summary, MB_ICONWARNING | MB_SETFOREGROUND);
    }

    // Stage marks exist only in the developer build and only record when a trace is requested.
    [Conditional("TESTS")]
    static void Mark(int id)
    {
#if TESTS
        PasteMark(id);
#endif
    }
#if TESTS
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern void PasteMark(int id);
    [DllImport("PasteWindow", ExactSpelling = true)]
    static extern int PasteOrder(char* order, int capacity);
#endif

    static List<string> drop;
    [UnmanagedCallersOnly]
    static int AddSource(char* path, int length)
    {
        try
        {
            var full = ShellIntegration.TransferPath(new string(path, 0, length));
            if (full == null) return 0;
            drop.Add(full);
            return 1;
        }
        catch { return 0; }
    }

    static int Main(string[] args)
    {
        try
        {
            using var sessions = Spacetide.Core.Scanning.WslSessions.Current = new Spacetide.Core.Scanning.WslSessions();
            Mark(1);
            Native.SetErrorMode(Native.GetErrorMode() | Native.SEM_FAILCRITICALERRORS);
            args = ShellIntegration.TakeNotes(args);
            // The folder to paste into is known from the first moment.
            handed = IsHanded(args);
            if (handed && args[0].Equals("move", StringComparison.OrdinalIgnoreCase)) PrepareMove();
            if (args.Length == 2 && ShellIntegration.IsPaste(args[0])) Expect(args[1]);
            else if (handed)
            {
                int target = HandedTarget(args);
                if (target >= 0) Expect(args[target]);
            }
#if TESTS
            else if (args.Length > 1 && args[0] == "--bench-paste") Expect(args[1]);
#endif
            Settings.LoadForTransfer();
            Mark(2);
            int test = 0;
#if TESTS
            tell = Environment.GetEnvironmentVariable("SPACETIDE_TEST_PASTE");
            Unattended = tell != null;
            if (Environment.GetEnvironmentVariable("SPACETIDE_TEST_ANSWER") == "yes") answerForTests = 6;
            if (args.Length > 0 && !ShellIntegration.IsPaste(args[0]) && !handed)
            {
                Unattended = true;
                int result = Test(args, out test);
                if (result >= 0) return result;
            }
            else
#endif
            {
                // The items and the folder handed over by a file manager, or the clipboard and File Explorer's folder.
                bool older = false;
                if (handed ? !Handed(args, out move, out sources, out destination, out older) :
                    args.Length != 2 || !ShellIntegration.IsPaste(args[0]) ||
                    !ShellIntegration.TransferRequest(args, out _, out destination) || destination == null) return 2;
                if (handed) earlier = HandedRest(args);
                ask = Settings.Current.PasteAsks && earlier == null && (handed || !ShellIntegration.FromShortcut);
                // (the setting is for the commands of other file managers; in SpaceTide the user chose)
                replaceOlder = handed && (older || Settings.Current.PasteReplaceOlder && !ShellIntegration.FromShortcut);
                if (handed) order = args;
                reviewNames = !replaceOlder;
                applyToAll = !handed && ShellIntegration.IsBatchPaste(args[0]);
                pasteReport = Settings.Current.PasteReport;
                pasteAtOnce = Settings.Current.PasteNameAtOnce;
                filesOn = Settings.Current.PasteShowFiles;
                if (!handed)
                {
                    drop = new();
                    int effect = PasteClipboard(&AddSource);
                    if (!ShellIntegration.ClipboardMatches())
                    {
                        Language();
                        throw new IOException(Get("The clipboard changed. Paste again."));
                    }
                    if (effect < 1 || drop.Count == 0)
                    {
                        Language();
                        throw new IOException(Get(effect < 0 ? "The Windows clipboard is unavailable. Try copying again." :
                            "Copy or cut files or folders in File Explorer first."));
                    }
                    replaceApproved = ShellIntegration.ReplaceApproved(applyToAll);
                    sources = drop.ToArray();
                    drop = null;
                    // (which of them are folders is read later, by the window, from this same clipboard: see Folders)
                    picked = sources.Length;
                    clipboardAt = ShellIntegration.GetClipboardSequenceNumber();
                    move = effect == 2;
                    if (move) PrepareMove();
                }
                if (Wsl.ReadOnly(destination) || move && Array.Exists(sources, Wsl.ReadOnly))
                {
                    Language();
                    throw new IOException(Get(Wsl.ReadOnlyNote));
                }
                // A cut pasted into the folder it is in changes nothing, as in File Explorer: those items stay where they
                // are, and a paste of only such items ends here, showing nothing.
                // (what an earlier run left can be sorted into other folders than this one)
                if (move && earlier == null && ShellIntegration.TransferPath(destination, destination: true) is string into)
                {
                    sources = CopyPlan.Elsewhere(sources, into);
                    if (sources.Length == 0) return 0;
                }
                pasteVerify = move ? Settings.Current.VerifyMoves : Settings.Current.PasteVerify;
                pasteVerify = ShellIntegration.VerifyPaste(pasteVerify, move);
                if (sources.Length > 0) ExpectSource(sources[0]);
            }
            // Items already on their way to this folder in another transfer, waiting or copying, are not sent there again
            // (OnTheirWay). A paste of nothing else adds no transfer: the one that takes them is picked in the list, as a
            // click on its row picks it, and comes to the front when this paste may. Nothing to ask, no report.
            // (what an earlier run left is this one's alone)
            OnTheirWay.Going by = default;
            string[] rest = earlier != null ? sources : OnTheirWay.Rest(sources, destination, out by);
            if (rest != null && rest.Length == 0)
            {
                bool front = InFront();
                // (a transfer with administrator rights takes no word from this one)
                if (PasteTakeOver(by.Program, front ? 1 : 0) == 0 && front
#if TESTS
                    && !Unattended
#endif
                    )
                {
                    Language();
                    MessageBoxW(ShellIntegration.PasteWindow, TextRuns.Boxed(Get("These files are already being copied or moved there.")), "SpaceTide", 0x40);
                }
                return 0;
            }
            sources = rest;
            Mark(3);
            return Ended(ask ? Ask(test) : Paste(test));
        }
        catch (Exception ex)
        {
#if TESTS
            if (Unattended) Console.Error.WriteLine(ex);
            else
#endif
            {
                // A failed clipboard read or unreadable file list has no selection to review.
                // Keep that report inactive. No transfer has started.
                if (sources == null)
                {
                    startupError = ex.Message;
                    if (PasteDialog(&Dispatch, move ? 1 : 0, 4) >= 0) return 1;
                }
                MessageBoxW(IntPtr.Zero, TextRuns.Boxed(ex.Message), "SpaceTide", 0x10);
            }
            return 1;
        }
        finally { ahead.Stop(); }
    }

    // A paste from the File Explorer window in front may come to the front, and so may files dropped in SpaceTide's own window.
    // One handed over by a file manager names no window, and never does.
    static bool InFront() => ShellIntegration.PasteInFront(ShellIntegration.GetForegroundWindow());

    // Warm WSL distro paths and local time zone without loading shell32.dll during startup.
    static void PrepareMove() => _ = Task.Run(() =>
    {
        Wsl.WarmKnown();
        // Warm the local time zone for the Undo filename while the transfer runs.
        // Settings may still be loading. Only Transfer decides whether to record Undo.
        if (Settings.Current.KeepMoveUndo) _ = TimeZoneInfo.Local;
    });

    // The destination's drive is queried in the background while the settings and the picked items are
    // read: the plan needs the answers, and they take most of a millisecond to come.
    static VolumeAhead drive, sourceDrive;
    static void Expect(string folder)
    {
        try
        {
            string target = ShellIntegration.TransferPath(folder, destination: true);
            if (target != null && (target = IgnoredPaths.Normalize(target)) != null && !Wsl.ReadOnly(target)) drive = new VolumeAhead(target);
        }
        catch { }       // (the plan asks for itself)
    }

    static void ExpectSource(string item)
    {
        try
        {
            // Avoid probing the same drive twice. CopyRun still resolves actual volume
            // roots, including mount points, before using any cached drive information.
            if (drive != null && string.Equals(Path.GetPathRoot(item), Path.GetPathRoot(destination), StringComparison.OrdinalIgnoreCase)) return;
            string path = IgnoredPaths.Normalize(item);
            if (path != null && !Wsl.ReadOnly(path)) sourceDrive = new VolumeAhead(path);
        }
        catch { }
    }

    // The question of a paste set to ask first: what was picked, where it goes and how. Nothing is written
    // before the answer. The window is built on a thread of its own; this thread meanwhile does what only
    // reads, so that the copy has less to wait for once the answer is there.
    static int Ask(int test)
    {
        Prepare(destination, false, true);
        if (PasteOpen(&Dispatch, move ? 1 : 0, test | WindowOptions(), 0) != 0)
        {
            Language();
            LookAhead();
            if (PasteJoin() < 0) return 2;
        }
        else
        {
            Language();
            if (PasteDialog(&Dispatch, move ? 1 : 0, test | WindowOptions()) < 0) return 2;
        }
        // (the window's own end has ended the program: see Quit)
        return exitCode;
    }

    // While the question is on the screen, list what was picked once, reading only. Nothing of that listing
    // is kept: what is copied is what is there after the answer, listed again then, which finds the folders
    // in memory instead of on the drive. It ends with the answer, and at a hundred thousand files.
    static CancellationTokenSource look;
    const long LookLimit = 100_000;
    static void LookAhead()
    {
        var cancel = new CancellationTokenSource();
        Volatile.Write(ref look, cancel);
        try
        {
            if (work != null || finished) return;
            string target = ShellIntegration.TransferPath(destination, destination: true);
            if (target == null) return;
            CopyPlan.Make(sources, target, CopyClash.Skip, Environment.ProcessorCount, cancel.Token,
                (files, bytes) => { if (files > LookLimit) cancel.Cancel(); }, move, duplicateInPlace: !move);
        }
        catch (Exception) { }       // (the listing after the answer says what is wrong)
    }

    // Choosing Paste on a folder is the go-ahead of a paste set to copy at once: the items and the folder are
    // both known, and nothing that exists there is replaced. This thread copies from the first moment. The window is built
    // beside it on a thread of its own once the copy has run a moment, shows the progress and ends with the report.
    static int Paste(int test)
    {
#if TESTS
        if (Unattended) MarkReady();
#endif
        Mark(11);
        // An immediate paste already reads through the transfer pipeline. Only
        // prefetch while a user decision gives the cache time to get ahead.
#if TESTS
        if (aheadMode == 2)
        {
            Prepare(destination, false, true);
            ahead.Wait(20);
        }
#endif
        Begin(pasteVerify);
        var done = new TaskCompletionSource<CopyResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        work = done.Task;
        bool window = PasteOpen(&Dispatch, move ? 1 : 0, test | 4 | WindowOptions(), windowAfter) != 0;
        try
        {
            // The same check the question's Copy button makes: a full path to a folder.
            string target = ShellIntegration.TransferPath(destination, destination: true) ??
                throw new IOException("Choose a folder or enter its full path, such as E:\\Backup.");
            done.SetResult(Transfer(destination = target, pasteVerify, false));
        }
        catch (OperationCanceledException) { done.SetCanceled(); }
        catch (Exception ex) { done.SetException(ex); }
        // A copy that ended before its window was on screen and did all it was asked ends here without one, as a
        // paste in File Explorer does: the files are there. One that has more to tell ends with the report.
        if (window && !pasteReport && done.Task.IsCompletedSuccessfully && Clean(done.Task.Result) && PasteQuiet() != 0)
        {
#if TESTS
            timed = done.Task.Result;
            if (test != 0 && !CorrectMode(done.Task.Result)) return 1;
#endif
            Quit(exitCode = 0);
            return exitCode;
        }
        PasteCompleted();
#if TESTS
        if (test != 0 && !waitWindow) Leave(done.Task);
#endif
        // Without a second thread the window opens now, straight to the report.
        if ((window ? PasteJoin() : PasteDialog(&Dispatch, move ? 1 : 0, test | 4 | WindowOptions())) < 0) return 2;
        TellUnwritten();
        return exitCode;
    }

    // The window's words and its number formats. The copy needs neither, so a paste that starts
    // at once leaves them to the window's thread. Keep the same culture and Unicode comparisons
    // for file names and exclusions.
    static readonly object wording = new();
    static bool worded;
    static void Language()
    {
        if (Volatile.Read(ref worded)) return;
        lock (wording)
        {
            if (worded) return;
            // Prepare number grouping for the item count and progress while the dialog opens.
            _ = Task.Run(() => System.Globalization.CultureInfo.CurrentCulture.NumberFormat);
            Region.Use(Settings.Current.RegionalFormat);
            Words.Initialize(Settings.Current.DisplayLanguage);
#if TESTS
            // (the checks, which read English words, with the window as it is in a language read from right to left)
            if (Environment.GetEnvironmentVariable("ST_FROM_RIGHT") != null) Region.TextsFromRight = true;
#endif
            Volatile.Write(ref worded, true);
        }
    }

    // The window's check box starts as the setting says. Its bar, from 512 up: 0 Windows' own, 1 Static, 2 Sweep,
    // 3 Blocks, 4 Moving chomper, as SpaceTide's Progress bars (PasteWindow.cpp: BarStyle).
    static int WindowOptions() => (pasteReport ? 8 : 0) | (pasteVerify ? 16 : 0) | (filesOn ? 256 : 0) |
        (Settings.Current.CopyWaitForDrive ? 4096 : 0) | (Settings.Current.TransferSquare ? 8192 : 0) |
        (Settings.Current.PasteVerify ? 16384 : 0) |
        Settings.Current.ShownBar switch
        {
            TransferBar.Still => 1, TransferBar.Sweep => 2, TransferBar.Blocks => 3, TransferBar.Chomper => 4, _ => 0
        } << 9;

    static void Begin(bool verify)
    {
        stop = new();
        progress = new();
        if (verify && !move) progress.SetVerifyAfter(true);
        listed = size = 0;
        showingQueue = leftQueue = false;
        queue = null;
        rows = null;
        graph = null;
        graphView = -1;
        filesTold = false;
    }

    static void Prepare(string target, bool buffered, bool immediate)
    {
        if (move || buffered || sources.Length > CopyReadAhead.MaxFiles || !ShellIntegration.AbsolutePath(target))
            ahead.Stop();
        else ahead.Schedule(sources, target, paste: immediate, ahead: immediate ? drive : null);
    }

    // How many of the picked items are folders, as File Explorer said it when they were copied or cut: its list of
    // them on the clipboard marks each file or folder, so nothing is read from the drive. -1 when that is not known:
    // a file manager handed them over, the clipboard has changed since, or some were left out (a cut into their own
    // folder). Read once, by the window, never before the copy starts.
    static int folders = -1, picked;
    static uint clipboardAt;
    static bool kindsRead;
    static int Folders()
    {
        if (kindsRead) return folders;
        kindsRead = true;
        if (handed || picked != sources.Length || clipboardAt == 0) return folders;
        int counted = PasteKinds(&CountFolders, picked);
        if (ShellIntegration.GetClipboardSequenceNumber() == clipboardAt) folders = counted;
        return folders;
    }

    [UnmanagedCallersOnly]
    static int CountFolders(byte* data, nuint size, int items)
    {
        try { return PickedKinds.Folders(data, (long)size, items); }
        catch { return -1; }
    }

    // The files of the transfer, for its list (Show activity), and its speed so far, for the graph above it.
    static volatile TransferRows rows;
    // A short transfer can end before the first tick. Keep samples from the
    // first tick even when the list is closed, and draw them only on demand.
    static TransferSpeed graph;
    static TransferSpeed Graph => graph ??= new();
    static int graphView = -1;
    static float[] points;
    static bool filesOn, filesTold;

    // The dialog asks for a row it draws: "name \t folder under the destination \t size", and what became of it.
    // No pointer into a managed string outlives the callback.
    [UnmanagedCallersOnly]
    static int RowText(int row, char* text, int capacity)
    {
        try
        {
            var shown = rows;
            if (shown == null) return -1;
            if (text == null) return shown.State(row);
            if (capacity < 4 || !shown.Describe(row, out string name, out string where, out long bytes)) return -1;
            string line = name + "\t" + (Region.TextsFromRight ? TextRuns.Steps(where) : where) + "\t" + Format.Bytes(bytes);
            int n = Math.Min(capacity - 1, line.Length);
            line.AsSpan(0, n).CopyTo(new Span<char>(text, n));
            text[n] = '\0';
            return shown.State(row);
        }
        catch { return -1; }
    }

    // One sample for the file under the heading and, if visible, the list and graph.
    static void ShowFiles()
    {
        var shown = rows;
        if (shown == null) return;
        shown.Look(filesOn);
        string name = shown.CurrentName;
        if (!finished && name != shownName)
        {
            shownName = name;
            PasteText(24, Short(shownName ?? Selection(), 64));
        }
        if (!filesOn) return;
        var curve = Graph;
        points ??= new float[TransferSpeed.Values];
        int n = curve.ReadChanges(points, finished, ref graphView);
        fixed (float* values = points) PasteFilesNow(shown.Current(), values, n, n < 0 ? null : curve.Axes());
    }

    static void Labels(bool running = false)
    {
        PasteText(0, "SpaceTide - " + (move ? Get("Move") : Get("Copy")));
        PasteText(1, move ? Get("Move") : Get("Copy"));
        PasteText(2, Get("Cancel"));
        PasteText(3, Get("Pause"));
        PasteText(4, Get("Destination"));
        PasteText(5, destination);
        PasteText(6, Get("Browse…"));
        PasteText(7, Get(!move ? "Verify all files after copying" : pasteVerify ? "Verify each copy before removing the original" :
            Settings.Current.SkipMoveFlush ? "Moves are not verified. Originals may be deleted before their copies are fully saved." :
            "Moves are not verified. A damaged copy could go undetected."));
        PasteText(8, Get("Fast copy (background writes)"));
        PasteText(9, Get(reviewNames ? "Ask before replacing files with the same name." : replaceOlder ? "An existing file is replaced if the copied one was changed more recently." :
            "Existing files are skipped."));
        // What was picked, never item by item: how many files and folders, and where from (as the app's question says it).
        PasteText(10, Selection());
        if (!running) PasteText(11, Origin());
        PasteText(17, Get(Settings.BackgroundWriteWarning));
        if (!move && ask) PasteText(22, Get(Settings.BackgroundWriteWarning) + "\r\n\r\n" + Get("Allow background writes?"));
        PasteText(18, Get("Choose a destination folder"));
        PasteText(21, Get("Keep window open"));
        PasteText(42, Get("Auto verify"));
        PasteText(32, Get(filesOn ? "Hide activity" : "Show activity"));
        PasteText(34, Get("Skip this file"));
        PasteText(35, string.Join("\t", Get("Waiting"), Get(move ? "Moving" : "Copying"), Get("Done"), Get("Failed"), Get("Skipped"),
            Get("Verifying"), Get("Verified"), Get("Name"), Get("Size"), Get("Status"), Get("Skip")));
        // Over the list of transfers, and under it for all of them.
        PasteText(41, string.Join("\t", Get("{0} running"), Get("{0} paused"), Get("{0} queued"), Get("{0} done"), Get("Pause all"),
            Get("Resume all"), Get("Clear finished")));
        // The question of the window's X while transfers are under way: for all of them, or for the one.
        PasteText(36, string.Join("\t", Get("Stop all transfers?"), Get("Stop the transfer?"),
            Get("Files already copied or moved stay in the destination. The rest stay in their original folders."),
            Get("Stop all"), Get("Stop"), Get("Keep going")));
    }

    // Whether every picked item is in the folder `target` itself. The first item settles most pastes: those into another
    // folder.
    static bool Beside(string[] items, string target)
    {
        if (items == null || items.Length == 0) return false;
        foreach (string item in items)
            if (CopyPlan.Elsewhere(new[] { item }, target).Length != 0) return false;
        return true;
    }

    // Where from and where it goes, in full. (how many there are, the count says)
    static string Paths() => Origin() + "\r\n→ " + destination;

    // Where the picked items are: the item itself when it is one, else the folder they are in, or "Several folders".
    static string Origin() => sources.Length == 1 ? sources[0] : ToolList.From(sources);

    // No exception may cross the native window procedure. Cancel is cooperative even on close.
    [UnmanagedCallersOnly]
    static int Dispatch(int action, int flags, char* path)
    {
        try
        {
            // (asked before the window is built, which needs no words for it)
            if (action == 9) return Soon() ? 1 : 0;
            Language();
            switch (action)
            {
                case 0:
                    if (startupError != null)
                    {
                        PasteText(0, "SpaceTide");
                        Finish(Get("Transfer interrupted"), startupError, true);
                        break;
                    }
                    Labels(flags != 0);
                    if (flags != 0) Running();
                    break;
                case 1:
#if TESTS
                    if (Unattended) MarkReady();
                    NoteOrder("question");
#endif
                    Mark(11);
                    if (work == null && !finished) Start(new string(path), (flags & 1) != 0, (flags & 2) != 0);
                    break;
                case 2:
                    Volatile.Read(ref look)?.Cancel();
                    if (work == null) return 1;
                    // Taken off the queue from its row in the list of transfers, before it began: nothing
                    // was changed, so its window goes without a report nobody asked for.
                    if (flags != 0 && queue?.Waiting == true) leftQueue = true;
                    ahead.Stop();
                    stop.Cancel();
                    going?.Dispose();       // (the same items pasted again now are a paste of their own)
                    pause.Set(false);
                    // The heading says it, and so does the transfer's row in the list of transfers.
                    PasteText(10, Get("Stopping…"));
                    PasteText(15, "");
                    PastePhase(3, -1);
                    break;
                case 3:
                    if (work != null && !stop.IsCancellationRequested && Volatile.Read(ref plan) != null)
                    {
                        pause.Set(!pause.Paused);
                        PasteText(3, Get(pause.Paused ? "Resume" : "Pause"));
                        PasteText(15, "");
                        eta.Reset();
                        // The heading says it, and so does the transfer's row in the list of transfers.
                        if (pause.Paused)
                        {
                            pausedAt = null;
                            PasteText(10, Get("Paused"));
                            PasteText(14, "");
                        }
                        Tick();
                        return pause.Paused ? 1 : 0;
                    }
                    break;
                case 4: Tick(); return progress.CanChooseVerification ? 0 : 1;
                case 13: return !move && progress.SetVerifyAfter(flags != 0) ? 1 : 0;
                case 14: return InFront() ? 1 : 0;
                case 18: return CheckNow() ? 1 : 0;
                case 19: return Region.TextsFromRight ? 1 : 0;
                case 5:
                    Mark(16);
#if TESTS
                    NoteOrder("progress");
#endif
                    if (work?.IsCompleted == true && Complete()) return 1;
                    break;
                case 6:
                    if (work == null && !finished) Prepare(new string(path), (flags & 2) != 0, false);
                    break;
                case 7:
#if TESTS
                    NoteOrder("end");
#endif
                    // The window closes. Stop has let it, so no copy is running.
                    Volatile.Read(ref look)?.Cancel();
                    ahead.Stop();
                    if (flags == 0) Quit(exitCode, window: true);
                    break;
                case 12:
                    var waiting = queue;
                    if (waiting != null && waiting.Waiting) waiting.StartNow = true;
                    break;
                case 10: return Settings.Current.DarkTransfer ? 1 : 0;
                case 17:
                    // A colour of SpaceTide's own look (flags: its part, and 256 for the dark look), or -1: the window's own.
                    var colours = Settings.Current.TransferLook((flags & 256) != 0);
                    int part = flags & 255;
                    return colours == null || part >= colours.Length ? -1 : (int)Settings.GdiColor(colours[part]);
                case 11:
                    if (flags != 0 && !pathsShown)
                    {
                        PasteText(11, Paths());
                        pathsShown = true;
                    }
                    PasteText(23, Get(flags != 0 ? "Hide activity details" : "Show activity details"));
                    break;
                case 15:
                    // Skip this file: the one picked in the list of files, or else the one being copied.
                    var files = rows;
                    if (files == null || work == null || stop.IsCancellationRequested) return 0;
                    return files.Skip(flags < 0 ? files.Current() : flags) ? 1 : 0;
                case 16:
                    // Show activity or Hide activity: kept for this transfer and the next ones, as Windows keeps its details.
                    filesOn = flags != 0;
                    Settings.SaveTransferOption("PasteShowFiles", filesOn);
                    PasteText(32, Get(filesOn ? "Hide activity" : "Show activity"));
                    ShowFiles();
                    break;
                case 8:
                    // The check box: kept for this paste and the next ones.
                    pasteReport = flags != 0;
                    Settings.SaveTransferOption("PasteReport", pasteReport);
                    break;
                case 20:
                    // Auto verify: kept for the next copies. (This one follows it in its own box: see PasteWindow.cpp.)
                    Settings.SaveTransferOption("PasteVerify", flags != 0);
                    break;
            }
        }
        catch (Exception ex)
        {
            if (work != null)
            {
                stop.Cancel();
                going?.Dispose();
                pause.Set(false);
            }
            else Finish(Get("Transfer interrupted"), ex.Message, true);
        }
        return 0;
    }

    static void Start(string input, bool verify, bool fast)
    {
        string target = ShellIntegration.TransferPath(input.Trim().Trim('"'), destination: true);
        if (target == null) { Retry("Choose a folder or enter its full path, such as E:\\Backup."); return; }
        if (Wsl.ReadOnly(target)) { Retry(Get(Wsl.ReadOnlyNote)); return; }
        destination = target;
        Volatile.Read(ref look)?.Cancel();
        Begin(verify);
        // The drive of the folder that was confirmed, asked while the worker lists.
        Expect(target);
        // Confirmation and destination validation are complete. Let the worker start
        // listing while the dialog switches to progress. Completion posts a message.
        work = Task.Run(() => Transfer(target, verify, fast));
        work.ContinueWith(_ => PasteCompleted(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        Running();
    }

    static bool pathsShown, leftQueue;
    static string shownName;

    // Keep the drive or share and destination folder recognizable during a transfer.
    // The full selection and target remain selectable in the expanded report.
    static string DestinationLabel(string folder)
    {
        if (folder.Length <= 48) return folder;
        string path = Path.TrimEndingDirectorySeparator(folder);
        string leaf = Path.GetFileName(path);
        string root = Path.GetPathRoot(path);
        if (leaf.Length == 0 || root.Length + leaf.Length >= path.Length) return folder;
        return Path.Join(root, "…", leaf);
    }

    // A name cut to about `most` letters, its ending kept. (Letters as wide as two count as two.)
    static int Wide(string text)
    {
        int n = text.Length;
        foreach (char c in text) if (c >= 0x2E80) n++;
        return n;
    }

    static string Short(string name, int most)
    {
        if (Wide(name) <= most) return name;
        string ending = Path.GetExtension(name);
        if (ending.Length > 8 || ending.Length == name.Length) ending = "";
        int keep = 0;
        for (int width = Wide(ending) + 1; keep < name.Length - ending.Length; keep++)
        {
            width += name[keep] >= 0x2E80 ? 2 : 1;
            if (width > most) break;
        }
        if (keep > 0 && char.IsHighSurrogate(name[keep - 1])) keep--;
        return name.Substring(0, keep) + "…" + ending;
    }

    static string Selection() => sources.Length == 1 ? Path.GetFileName(sources[0]) : ToolList.Picked(sources.Length, Folders());

    static void Running()
    {
        PasteText(27, CopyStatus.VerificationLabel(move));
        shownName = null;
        PasteText(10, Get(move ? "Preparing to move" : "Preparing to copy"));
        string selection = Selection();
        PasteText(25, Get(move ? "Move" : "Copy") + "   " + selection);
        // (in full: its row in the list of transfers shortens it to the room it has, and its tip shows it whole)
        PasteText(26, destination);
        PasteText(0, string.Format(Get(move ? "Move to {0}" : "Copy to {0}"), DestinationLabel(destination)));
        PasteText(24, Short(selection, 64));
        // (in full at the top of its activity, Show activity)
        PasteText(11, Paths());
        pathsShown = true;
        PasteText(14, "");
        PasteText(15, "");
        PasteText(13, Get("Checking files and available space…"));
        PasteText(2, Get("Stop"));
        PastePhase(1, -1);
        ShowQueue();
    }

    static void ShowQueue()
    {
        bool waiting = queue?.Waiting == true;
        if (showingQueue == waiting) return;
        showingQueue = waiting;
        PasteText(3, Get(waiting ? "Start now" : "Pause"));
        PasteText(10, Get(waiting ? "Queued" : move ? "Preparing to move" : "Preparing to copy"));
        PasteText(13, Get(waiting ? "Waiting for another transfer to finish." : "Checking files and available space…"));
        PastePhase(waiting ? 5 : 1, -1);
    }

    static CopyResult Transfer(string target, bool verify, bool fast)
    {
        var result = StuckCalls.Guard(stop.Token, _ => Carry(target, verify, fast));
        if (order != null) TellLeft(order, () => Told(result));
        PassOn(result, target, verify);
        return result;
    }

    static CopyPlan.Report Told(CopyResult result) => Volatile.Read(ref plan).Told(result, sources, rows?.Items);

    static string[] order;
    // What an earlier run did, of which this one takes the rest.
    static CopyPlan.Earlier earlier;
    // The program that does with administrator rights what this one may not, and the files it reads.
    static IntPtr passedOn;
    static HandedFiles passedFiles;
    static bool leftSome;   // what it is not asked to do: not all of this was done, however well that one ends
    static string locked;

    // What only an administrator may do is asked for once the rest is done. Windows starts this program once more, with the
    // rights, for that alone: its window takes the place of this one.
    static void PassOn(CopyResult result, string target, bool verify)
    {
        var done = Volatile.Read(ref plan);
        if (earlier != null || done == null || (locked = done.Locked(result)) == null || !Elevation.Sees(sources.Append(target).Append(Path.GetTempPath()))) return;
        string into = CopyRun.FolderId(target);
        leftSome = result.Skipped + result.TakenOff + result.LinksLeft + result.StreamsLost > 0;
        if (PasteQuestion(null, null, &Permit, IntPtr.Zero) != 1) return;
        try
        {
            passedFiles = new HandedFiles(sources, done.Rest((folder, part, file) => false, settled: true));
            passedOn = WithRights(passedFiles.Order(target, move) +
                ShellIntegration.AsArguments(ShellIntegration.PasteNotes(1, ShellIntegration.PasteWindow, false, verify, into)), ShellIntegration.GetForegroundWindow());
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        finally { if (passedOn == IntPtr.Zero) passedFiles?.Dispose(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ShellExecuteInfo
    {
        public int Size;
        public uint Mask;
        public IntPtr Owner;
        public char* Verb, File, Parameters, Directory;
        public int Show;
        public IntPtr Instance, IdList;
        public char* Class;
        public IntPtr ClassKey;
        public uint HotKey;
        public IntPtr Icon, Process;
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    static extern int ShellExecuteExW(ShellExecuteInfo* info);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    static extern int GetExitCodeProcess(IntPtr process, int* code);

    // This program once more, with administrator rights. None if the user said no, or Windows could not and has said why.
    // (System.Diagnostics.Process does no more than this, and would make the program a good deal larger.)
    static IntPtr WithRights(string arguments, IntPtr owner)
    {
        const uint noCloseProcess = 0x40, noAsync = 0x100;
        IntPtr started = IntPtr.Zero;
        // (what the shell asks for that may need an apartment of its own)
        var asks = new Thread(() =>
        {
            fixed (char* verb = "runas", file = Environment.ProcessPath, all = Elevation.WithSettings(Elevation.WithData(arguments)))
            {
                var info = new ShellExecuteInfo { Size = sizeof(ShellExecuteInfo), Mask = noCloseProcess | noAsync, Owner = owner, Verb = verb, File = file, Parameters = all, Show = 1 };
                if (ShellExecuteExW(&info) != 0) started = info.Process;
            }
        });
        asks.SetApartmentState(ApartmentState.STA);
        asks.Start();
        asks.Join();
        return started;
    }

    [UnmanagedCallersOnly]
    static int Permit(IntPtr owner, IntPtr state)
    {
        try
        {
#if TESTS
            if (Unattended && PasteConflict.ShownForTests == null) return answerForTests == 6 ? 1 : 2;
#endif
            Language();
            return PasteConflict.Ask(owner, Get("Needs administrator rights."), locked, Elevation.WindowsAsks ? Get("Windows will ask for your permission.") : null, Get(move ? "Move" : "Copy")) ? 1 : 2;
        }
        catch (Exception) { return 2; }
    }

    // It is over when the program that took the rest is.
    static int Ended(int code)
    {
        if (passedOn == IntPtr.Zero) return code;
        WaitForSingleObject(passedOn, uint.MaxValue);
        passedFiles.Dispose();
        TellUnwritten();
        return GetExitCodeProcess(passedOn, &code) != 0 && (code != 0 || !leftSome) ? code : 1;
    }

    static OnTheirWay going;
    static CopyResult Carry(string target, bool verify, bool fast)
    {
        // (from its turn's wait to its end, or to Stop, it takes these items there: a paste of them meanwhile adds nothing)
        using var published = going = OnTheirWay.Publish(sources, target, move: move);
        var token = stop.Token;
        // (a copy pasted into its items' own folder makes numbered copies beside them at once, as File Explorer does, while
        // another transfer copies: it takes no turn, and each copy claims the next free number as it starts, "(2)" while
        // another copy writes "(3)", so two of them never meet)
        bool beside = !move && Beside(sources, target);
        using var turn = Settings.Current.PasteJobs == Settings.ParallelTransfers || beside ? null : new PasteQueue(sources, target, Settings.Current.PasteJobs);
        queue = turn;
        turn?.Enter(sources, target, move, token);
        token.ThrowIfCancellationRequested();
        Mark(12);
        // With administrator rights only the folder counts that the user saw, not what stands under its name by now.
        string seen = ShellIntegration.PasteFolderId;
        void Same(string id)
        {
            if (seen.Length > 0 && id != seen) throw new IOException("The destination changed while waiting. Choose it again.");
        }
        CopyPlan Listed(CopyClash clash)
        {
            var made = CopyPlan.Make(sources, target, clash, Environment.ProcessorCount, token,
                (files, bytes) => { Interlocked.Exchange(ref listed, files); Interlocked.Exchange(ref size, bytes); },
                move, reportIgnoredPicks: true, deferShellSafety: move && !ask, duplicateInPlace: !move, earlier: earlier);
            if (made.TargetSeen is { } id) Same(CopyRun.AsText(id));
            return made;
        }
        if (seen.Length > 0) Same(CopyRun.FolderId(target));
        earlier?.MakeFolders();
        var ready = Listed(replaceApproved ? CopyClash.Replace : reviewNames ? CopyClash.Review : CopyClash.ReplaceOlder);
        token.ThrowIfCancellationRequested();
        if (ready.Replaced == 0) ready.Clash = CopyClash.Skip;      // (none was counted, so none gives way later either)
        else if (!reviewNames && !replaceOlder)
        {
            int answer = ReplaceOlder(ready, target);
            if (answer == 2) { stop.Cancel(); token.ThrowIfCancellationRequested(); }
            if (answer != 6) ready = Listed(CopyClash.Skip);         // No: they stay, and the rest is copied
            token.ThrowIfCancellationRequested();
        }
        Mark(13);
        string room = CopyRun.NoRoom(ready);
        if (room != null) throw new IOException(room);
        token.ThrowIfCancellationRequested();
        bool prepared = ahead.Stop();
        // Asked at the first moment in a paste that starts at once, and with the answer in one that asks.
        // It serves the folder it was asked for, once.
        var known = drive;
        drive = null;
        var knownSource = sourceDrive;
        sourceDrive = null;
        // (as chosen until now: its box can be ticked while it waits its turn)
        if (!move) verify = progress.ToBeChecked;
        bool each = move ? verify : progress.ChecksEach(ready.Replaced != 0);
        var options = new CopyOptions { Move = move, RecordUndo = move && Settings.Current.KeepMoveUndo, KeepForCheck = !move,
            Verify = each, SkipMoveVerification = move && !verify,
            SkipMoveFlush = move && !verify && Settings.Current.SkipMoveFlush,
            FileLimit = Settings.Current.CopyThreads,
            AllowWriteBehind = !move && !verify && (fast || !Settings.Current.CopyWaitForDrive), SourcePrepared = prepared,
            Pause = pause, TargetVolume = known, SourceVolume = knownSource,
            NameAtOnce = !verify && (!Settings.Current.CopyWaitForDrive || (pasteAtOnce && !ask)),
            WaitForDrive = Settings.Current.CopyWaitForDrive && !fast && (!pasteAtOnce || ask) };
        if (ready.Clash == CopyClash.Review) options.Review = Review;
        // The list of its files, for Show activity, and what that list skips: nothing per file until it is shown.
        var shown = new TransferRows(ready, progress) { CheckedAsCopied = each };
        options.Items = shown.Items;
        rows = shown;
        // (each file a check after copying finds the same is shown checked in that list)
        if (!each) progress.FileVerified = shown.Checked;
#if TESTS
        Tune(options);
#endif
        watch.Restart();
        Volatile.Write(ref plan, ready);
        Mark(14);
        var result = WorkPause.Run(pause, () => CopyRun.Run(ready, options, token, progress));
        Mark(15);
        replaced = CopyHistory.Replaced(ready);
        var elapsed = watch.Elapsed - pause.Held;
        // Start confirmation while history is written. Quit still waits for every file.
        if (result.Unconfirmed != null) checks.Add(WriteCheck.Start(result.Unconfirmed, result.DiskSenders));
        CopyHistory.Record(result, sources, target, handed ? "handed" : "paste", replaced, elapsed);
        Mark(38);
        return result;
    }

    static ConflictChoice Review(CopyConflict item, CancellationToken token)
    {
        var state = GCHandle.Alloc((item, token));
        try { return (ConflictChoice)PasteQuestion(null, null, &Compare, GCHandle.ToIntPtr(state)); }
        finally { state.Free(); }
    }

    [UnmanagedCallersOnly]
    static int Compare(IntPtr owner, IntPtr state)
    {
        try
        {
            Language();
            var (item, token) = ((CopyConflict, CancellationToken))GCHandle.FromIntPtr(state).Target;
            return (int)PasteConflict.Show(owner, item, applyToAll, token);
        }
        catch { return (int)ConflictChoice.Cancel; }
    }

    // Yes (6), No (7) or Cancel (2) to replacing the older files there, which the plan has counted.
    static int ReplaceOlder(CopyPlan ready, string target)
    {
#if TESTS
        if (Unattended) return answerForTests;
#endif
        Language();
        return PasteQuestion(TextRuns.Boxed(ToolList.Count(ready.Replaced, "file", "files") + " (" + Format.Bytes(ready.ReplacedBytes) + ")\n" + target +
            "\n\n" + Get("An existing file is replaced if the copied one was changed more recently.") +
            "\n\n" + Get("Replace") + "?"), "SpaceTide - " + (move ? Get("Move") : Get("Copy")), null, IntPtr.Zero);
    }

    static (int Phase, long Files, long Bytes, long Other)? pausedAt;

    static void Tick()
    {
        if (work == null || stop.IsCancellationRequested) return;
        ShowQueue();
        if (showingQueue) return;
        // (Verify on a finished copy: until its check has begun, the window says what it said when it began)
        if (rechecking && progress.Phase != 4) return;
        var current = Volatile.Read(ref plan);
        if (current == null)
        {
            long files = Interlocked.Read(ref listed);
            if (files > 0) PasteText(13, ToolList.Count(files, "file", "files") + ", " + Format.Bytes(Interlocked.Read(ref size)));
            return;
        }
        // Writes already sent to the drive can finish after Pause. Keep the count and the bar
        // current, without redrawing a settled window or adding samples to the speed graph.
        bool paused = pause.Paused;
        if (paused)
        {
            int phase = progress.Phase;
            var now = (phase, phase == 4 ? progress.FilesChecked() : progress.Files(),
                phase == 4 ? progress.Checked() : progress.Bytes(), phase == 3 ? progress.Removed() : progress.Dropped());
            if (pausedAt == now) return;
            pausedAt = now;
        }
        // (a check asked for afterwards goes on from what the copy took, not from how long its report stood open)
        var active = rechecking ? copyTook + (progress.VerificationTime?.Invoke() ?? TimeSpan.Zero) : watch.Elapsed - pause.Held;
        var p = CopyStatus.Read(current, progress, active, paused ? null : speed);
        // The graph keeps the speed of the copying itself, over its time without pauses, whether or not it is shown.
        if (!paused && progress.Phase == 1 && p.Fraction >= 0) Graph.Add(active.TotalSeconds, p.Rate);
        if (!filesTold && rows is TransferRows shown)
        {
            filesTold = true;
            PasteFiles(shown.Count, &RowText);
        }
        ShowFiles();
        if (!paused)
        {
            PasteText(10, p.Title);
            PasteText(14, p.Speed);
            PasteText(15, eta.Sample(p.Fraction, active.TotalSeconds, phase: p.Title));
        }
        PasteText(13, p.Count);
        PasteText(38, TransferSpeed.Clock((long)active.TotalSeconds));
        PastePhase(2, p.Fraction < 0 ? -1 : (int)(100 * p.Fraction));
#if TESTS
        Picture(p.Fraction);
#endif
    }

    static bool Success(CopyResult r) => !r.Stopped && r.Failed + r.Kept + r.Skipped + r.LinksLeft + r.StreamsLost == 0;

    // A copy or move that did all it was asked, older files replaced as agreed included: its window closes by itself.
    // A note to read (dates not kept, files Windows may still be writing, a file skipped with Skip this file) keeps the
    // report. The app's own window keeps it for the same reasons.
    static bool Clean(CopyResult r) => CopyStatus.Clean(r);

    // Whether the copy says it ends within a third of a second: its window then waits a little more, so as not to flash.
    // Never throws: Dispatch stops the copy on an exception.
    static bool Soon()
    {
        try
        {
            var current = Volatile.Read(ref plan);
            if (current == null || work == null || pause.Paused) return false;
            var active = watch.Elapsed - pause.Held;
            double fraction = CopyStatus.Read(current, progress, active).Fraction;
            return fraction >= 0.05 && active.TotalSeconds * (1 - fraction) / fraction < 0.33;
        }
        catch { return false; }
    }

    // True when the window goes without a report: the copy did all it was asked, and the window is not kept open.
    static bool Complete()
    {
        var done = work;
        work = null;
        ahead.Stop();
        bool canceled = stop.IsCancellationRequested;
        stop.Dispose();
        bool again = rechecking;
        rechecking = false;
        // (a check asked for once the copy was done fails the run until it is found good)
        if (again) exitCode = 1;
        try
        {
            var r = done.GetAwaiter().GetResult();
            if (passedOn != IntPtr.Zero) return true;
            // (a copy checked once it was done took as long as it copied, and then as long as it was checked)
            var took = again ? copyTook + (progress.VerificationTime?.Invoke() ?? TimeSpan.Zero) : watch.Elapsed - pause.Held;
            var report = CopyStatus.Describe(r, took, headed: true);
#if TESTS
            if (Unattended)
            {
                timed = r;
                if (!CorrectMode(r, again)) throw new IOException("Unexpected verification mode or byte count.");
            }
#endif
            // (the links it left were named by the run before this one)
            bool rest = earlier != null && !r.Stopped && r.Failed + r.Kept + r.Skipped + r.StreamsLost == 0;
            // (a file skipped in the window is not there: not all of it was done)
            if ((Success(r) || rest) && r.TakenOff == 0 && (!again || r.CheckLater == null)) exitCode = 0;
            if (again && order != null) TellLeft(order, () => Told(r));
            // Verify, while the copy can still be checked; once asked, the window stays to say what the check found.
            checkable = r.CheckLater != null ? r : null;
            if (!again) copyTook = took;
            PasteText(37, checkable == null ? "" : Get("Verify"));
            if (Clean(r) && !pasteReport && !again) return true;
            string gaveWay = replaced == 0 ? "" : "\n\n" + Get("Replaced") + " " + replaced.ToString("N0");
            // (in the window that showed its progress: its count, its speed and its time where they were while it copied)
            var current = Volatile.Read(ref plan);
            var ended = CopyStatus.Ended(r, current, progress, took);
            int percent = r.Stopped && current != null ? (int)(100 * Math.Max(0, CopyStatus.Read(current, progress, watch.Elapsed).Fraction)) : 100;
            Ended(ended.Count, ended.Speed, ended.Took);
            Finish(CopyStatus.Title(r),
                ended.Notes + gaveWay + (string.IsNullOrEmpty(ended.Details) ? "" : "\n\n" + ended.Details),
                !r.Stopped && !Success(r), r.Stopped, percent);
        }
        catch (OperationCanceledException)
        {
            if (leftQueue && plan == null && !pasteReport) return true;
            Ended(plan == null ? "" : null, "", Took());
            Finish(Get("Stopped"), Get(plan == null ? "No files were changed." :
                "Files already copied or moved are kept. Check the destination before trying again."), stopped: true);
        }
        catch (Exception ex)
        {
            if (plan == null && !canceled) Retry(ex.Message);
            else
            {
                Ended(plan == null ? "" : null, "", Took());
                Finish(Get("Transfer interrupted"), ex.Message, true);
            }
        }
        return false;
    }

    // Verify, on a copy done and not checked: its copies are checked now, in the same window, each file in its list as it
    // is checked. Pause and Stop work as they did while it copied; stopped, the copy can be checked again.
    static bool CheckNow()
    {
        var copy = checkable;
        var check = copy?.CheckLater;
        if (check == null || work != null) return false;
        checkable = null;
        rechecking = true;
        finished = false;
        stop = new();
        var token = stop.Token;
        eta.Reset();
        PasteProblem(0);
        PastePhase(2, 0);
        PasteText(2, Get("Cancel"));
        PasteText(3, Get("Pause"));
        // (until the check has begun, the window says only that it checks, as the app's does)
        PasteText(10, Get("Verifying"));
        PasteText(13, "");
        PasteText(14, "");
        PasteText(15, "");
        rows?.PrepareCheck();
        ShowFiles();
        var writing = checks.Count == 0 ? null : checks.FindAll(written => !written.IsCompleted);
        work = Task.Run(() =>
        {
            // A copy that finished early is checked once it is on the drive: its write check holds each file until then
            // (a large file on a hard drive for seconds), and a check that met it would find the copy held. Stopped
            // meanwhile, it can be checked again, as after a check stopped on its way.
            if (writing != null)
                foreach (var writer in writing)
                {
                    try { writer.Wait(token); }
                    catch (OperationCanceledException) { return copy; }
                    catch (AggregateException) { }   // The other writers still have to finish.
                }
            if (token.IsCancellationRequested) return copy;
            return WorkPause.Run(pause, () =>
            {
                check(token, progress);
                return copy;
            });
        });
        work.ContinueWith(_ => PasteCompleted(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        Tick();
        return true;
    }

    static void Retry(string message)
    {
        Labels();
        PasteText(12, Plain(message).ReplaceLineEndings("\r\n"));
        PastePhase(0, -1);
    }

    // problem: the report has something to review, and its heading and its row in the list of transfers say so.
    // Windows names a path the long way in its own messages ("\\?\C:\..."): people know it without that.
    static string Plain(string message) => message.Replace(@"\\?\UNC\", @"\\").Replace(@"\\?\", "");

    // A transfer's end in the window that showed its progress: the count (null: as it last was), the speed and the time
    // where they were while it copied.
    static void Ended(string count, string speed, string took)
    {
        if (count != null) PasteText(13, count);
        PasteText(14, speed);
        PasteText(15, "");
        PasteText(38, took);
    }

    static string Took() => Format.Duration(watch.Elapsed - pause.Held);

    // percent: how far the bar got, in a window that showed it (-1: not said).
    static void Finish(string title, string text, bool problem = false, bool stopped = false, int percent = -1)
    {
        finished = true;
        shownName = null;
        ShowFiles();
        PasteProblem(problem ? 1 : stopped ? 2 : 0);
        PasteText(10, title);
        if (startupError == null)
        {
            PasteText(24, sources.Length == 1 ? Short(Selection(), 64) : "");
            PasteText(23, Get("Show activity details"));
        }
        PasteText(16, Plain(text).ReplaceLineEndings("\r\n"));
        PasteText(2, Get("OK"));
        PastePhase(4, percent);
    }
}
