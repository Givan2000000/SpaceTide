using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Interop;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>
    /// Files pasted or dropped into a folder that SpaceTide shows.  The program that pastes in File Explorer does the work, with its
    /// window, its questions and its settings; the scan takes in what it changed.
    /// </summary>
    static class PasteHere
    {
        sealed class Work
        {
            public string[] Changed, Trees;

            public void SetPaths(string[] paths, string target, bool move)
            {
                // The separate Explorer helper may merge folders. Its top-level names bound the
                // subtrees to check, including partial moves. Newly numbered names appear in target.
                var destinations = paths.Select(path => FileTree.Join(target, FileTree.NameIn(path.TrimEnd('\\'))));
                Trees = (move ? destinations.Concat(paths) : destinations).ToArray();
                Changed = Trees.Append(target).ToArray();
            }
            public Process Worker;
            public FileStream List;
        }
        static readonly List<Work> Running = new List<Work>();

        /// <summary>What the clipboard holds, copied or cut, into this folder.</summary>
        internal static async Task Clipboard(MainWindow main, string folder)
        {
            bool refused = await Refused(folder);
#if TESTS
            if (Started != null) { Started(refused ? "refused" : null, folder); return; }
#endif
            uint sequence = ShellIntegration.GetClipboardSequenceNumber();
            if (!FilesOut.Offered)
            {
                main.Toast(Words.Get("Copy or cut files or folders in File Explorer first."));
                return;
            }
            if (refused)
            {
                // (Windows itself asks for the rights, as it does for its own paste)
                if (!Dialogs.Confirm(main, Words.Get("Needs administrator rights."), folder + "\n\n" + Words.Get("Use File Explorer or your current paste handler."), Words.Get("System paste"))) return;
                try { new ExplorerFolder(folder).Paste(sequence); }
                catch (Exception ex) { main.Toast(CopyStatus.Reason(ex.GetBaseException().Message), kind: NoteKind.Problem); }
                return;
            }
            var frame = new WindowInteropHelper(main).Handle;
            await Follow(main, folder, () =>
            {
                var work = new Work { Changed = new[] { folder }, Worker = ExplorerPaste.Launch(new ExplorerFolder(folder), sequence, frame, false, null) };
                try
                {
                    FileDrop.Capture(sequence, preview: true, out var paths, out bool move);
                    work.SetPaths(paths, folder, move);
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is IOException) { }   // (the clipboard is in use: what was cut is found gone later)
                return work;
            });
        }

        /// <summary>Whether files can be handed over: the program that pastes is there.  (An app folder without it copies from its own page.)</summary>
        internal static bool Takes =>
#if TESTS
            Started != null ||
#endif
            Path.GetFileName(ShellIntegration.PasteProgram(ShellIntegration.ExePath)) is string name &&
#if HOSTED_DESKTOP
            name.Length > 0;
#else
            name.Equals("SpaceTideHelper.exe", StringComparison.OrdinalIgnoreCase);
#endif

#if TESTS
        /// <summary>For the checks: the order that would be given (none: a paste) and its folder.  No program is started.</summary>
        internal static Action<string, string> Started;
#endif

        /// <summary>A folder that only administrators may add files to, such as those of installed programs.</summary>
        static Task<bool> Refused(string folder) => Task.Run(() => !Elevation.IsAdministrator && new ExplorerFolder(folder).AccessDenied());

        internal static async Task Give(MainWindow main, string[] paths, string folder, bool move)
        {
            if (await Refused(folder))
            {
                main.Toast(Words.Get("Needs administrator rights.") + " " + folder, Words.Get("Restart as administrator"), main.RestartAsAdmin, kind: NoteKind.Problem);
                return;
            }
#if TESTS
            if (Started != null) { Started((move ? "move " : "copy ") + string.Join("|", paths), folder); return; }
#endif
            var frame = new WindowInteropHelper(main).Handle;
            await Follow(main, folder, () =>
            {
                var work = new Work { List = Written(paths) };
                work.SetPaths(paths, folder, move);
                Settings.Current.WaitForSave();   // (the helper reads them)
                try { work.Worker = ExplorerPaste.Hand(Order(work.List.Name, folder, move), frame); }
                catch
                {
                    Drop(work);
                    throw;
                }
                return work;
            });
        }

        /// <summary>The command line for the program that pastes: a list, as a selection can be longer than a command line.</summary>
        internal static string Order(string list, string folder, bool move) =>
            (move ? "move " : "copy ") + ShellIntegration.QuoteArg("*" + list) + " " + ShellIntegration.QuoteArg(folder);

        /// <summary>The list of files, open so that nothing can change it until it was read.</summary>
        internal static FileStream Written(string[] paths)
        {
            var text = new StringBuilder("\uFEFF");
            foreach (string path in paths) text.Append('"').Append(path).Append("\"\r\n");   // (in quotes: a name can end with a space)
            var bytes = Encoding.Unicode.GetBytes(text.ToString());
            string name = Path.Combine(Path.GetTempPath(), "SpaceTide-" + Guid.NewGuid().ToString("N") + ".txt");
            File.WriteAllBytes(name, bytes);
            var list = new FileStream(name, FileMode.Open, FileAccess.Read, FileShare.Read);
            var read = new byte[bytes.Length];
            int got = 0;
            for (int n; got < read.Length && (n = list.Read(read, got, read.Length - got)) > 0;) got += n;
            if (list.Length == bytes.Length && got == bytes.Length && read.SequenceEqual(bytes)) return list;
            list.Dispose();
            throw new IOException(Words.Get("An item changed. Select it again."));
        }

        static void Drop(Work work)
        {
            if (work.List == null) return;
            work.List.Dispose();
            try { File.Delete(work.List.Name); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        static async Task Follow(MainWindow main, string folder, Func<Work> start)
        {
            Work work;
            try
            {
                work = await Task.Run(() => Directory.Exists(folder) ? start() : throw new DirectoryNotFoundException());
            }
            catch (Exception ex) when (ex is Win32Exception || ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                main.Toast(string.Format(Words.Get("Could not open {0}"), folder) + (ex is DirectoryNotFoundException ? "" : ": " + ex.Message), kind: NoteKind.Problem);
                return;
            }
            Running.Add(work);
            await Ended(work.Worker);
            Running.Remove(work);
            work.Worker.Dispose();
            Drop(work);
            if (main.IsClosed) return;
            MovedAway.Look(main);
            main.RefreshAfterFileChanges(work.Changed, work.Trees);
        }

        /// <summary>(told by Windows: a report can stay open for hours, and no thread waits that long for it)</summary>
        static Task Ended(Process worker)
        {
            var ended = new TaskCompletionSource<bool>();
            worker.Exited += (s, e) => ended.TrySetResult(true);
            worker.EnableRaisingEvents = true;
            return ended.Task;
        }

        /// <summary>SpaceTide closes; the copies go on without it.</summary>
        internal static void End()
        {
            foreach (var work in Running) Drop(work);
        }

        /// <summary>The window is used again while files are still copied, or their report is still open: what is there so far is shown.</summary>
        internal static void Look(MainWindow main)
        {
            foreach (var work in Running) main.RefreshIfQuick(work.Changed);
        }
    }
}
