using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>
    /// Files pasted or dropped into a folder that SpaceTide shows.  SpaceTide copies them itself (<see cref="TransferHere"/>).  With
    /// Settings.PasteInWindow the program that pastes in File Explorer does it, with its window; the scan takes in what it changed.
    /// </summary>
    static class PasteHere
    {
        sealed class Work
        {
            public string[] Changed, Trees;

            /// <param name="rest">What a run did before: files can have folders of their own.</param>
            public void SetPaths(string[] paths, string target, bool move, CopyPlan.Earlier rest = null)
            {
                // The separate Explorer helper may merge folders. Its top-level names bound the
                // subtrees to check, including partial moves. Newly numbered names appear in target.
                var destinations = paths.Select(path => FileTree.Join(target, FileTree.NameIn(path.TrimEnd('\\'))));
                Trees = (move ? destinations.Concat(paths) : destinations).ToArray();
                Changed = Trees.Append(target).Concat(rest == null ? new string[0] : paths.Select(rest.FolderOf).Where(folder => folder != null).Distinct(StringComparer.OrdinalIgnoreCase)).ToArray();
            }
            public Process Worker;
            public HandedFiles Files;
            public NamedPipeServerStream Pipe;
            /// <summary>What the program says it did and left, or null.</summary>
            public Task<CopyPlan.Report> Left;
            volatile bool _telling;

            /// <summary>Lets the program with administrator rights say what it did. (It writes no file for it: under a name in a
            /// folder of the user it could be led to another.)</summary>
            public string Listen()
            {
                string name = HandedFiles.Pipe + Guid.NewGuid().ToString("N");
                Pipe = new NamedPipeServerStream(name.Substring(name.LastIndexOf('\\') + 1), PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                Left = Task.Run(async () =>
                {
                    try
                    {
                        await Pipe.WaitForConnectionAsync();
                        _telling = true;
                        var said = new MemoryStream();
                        await Pipe.CopyToAsync(said);
                        said.Position = 0;
                        return CopyPlan.Report.Last(said);
                    }
                    catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is OperationCanceledException) { return null; }
                });
                return " " + HandedFiles.LeftOption + name;
            }

            /// <summary>Once the program has ended: what it said, or null. One that was stopped early says nothing, and is not waited for.</summary>
            public async Task<CopyPlan.Report> Said()
            {
                for (int i = 0; i < 2 && !Left.IsCompleted; i++) await Task.WhenAny(Left, Task.Delay(_telling ? 60000 : 500));
                return Left.IsCompleted ? await Left : null;
            }

            public void Dispose()
            {
                Worker?.Dispose();
                Files?.Dispose();
                Pipe?.Dispose();
            }
        }
        static readonly List<Work> Running = new List<Work>();

        /// <summary>What the clipboard holds, copied or cut, into this folder.</summary>
        internal static async Task Clipboard(MainWindow main, string folder)
        {
            if (ReadOnly(main, folder)) return;
#if TESTS
            if (Started != null && (V.Copied == null || FilesOut.Offered)) { Started(await Locked(folder, null, false) != null ? "administrator" : null, folder); return; }
#endif
            uint sequence = ShellIntegration.GetClipboardSequenceNumber();
            bool server = ServerFolder.Is(folder);
            if (!FilesOut.Offered)
            {
                var given = V.CopiedData();
                if (given != null && GivenFiles.In(given))
                {
                    GivenFiles.Take(main, given, folder, name => Panel(main, folder)?.GoTo(name));
                    return;
                }
                // (the path of a file or folder leads to it, and a picture, such as a screenshot, becomes a file)
                if (main.GoToCopied()) return;
                if (given != null && !server && (given.GetDataPresent("PNG") || given.GetDataPresent(System.Windows.DataFormats.Bitmap, true))) await AsFile(main, folder, name => Panel(main, folder)?.GoTo(name));
                else main.Toast(Words.Get("Copy or cut files or folders in File Explorer first."));
                return;
            }
            string page = main.CurrentPage;
            string[] paths = null;
            bool move = false;
            try { sequence = await Task.Run(() => FileDrop.Capture(sequence, preview: true, out paths, out move)); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is IOException)
            {
                main.Toast(CopyStatus.Sentence(ex.Message), kind: NoteKind.Failure);
                return;
            }
            using var linux = server && !move ? null : main.ReadLinux(paths);
            if (linux != null && !await linux.Ready(move)) return;
            if (server)
            {
                await ZipOut.Send(main, (FrameworkElement)main.ViewHost.Content, paths, folder);
                return;
            }
            var landed = Panel(main, folder)?.Awaits();
            if (await Locked(folder, paths, move) is { } locked)
            {
                if (CanAsk(paths, folder))
                {
                    if (await AsAdministrator(main, paths, folder, move, locked, landed: landed) == true && move) FilesOut.Moved(sequence);
                    return;
                }
                // (File Explorer asks for the rights itself)
                if (!Dialogs.Confirm(main, Words.Get("Needs administrator rights."), locked + "\n\n" + Words.Get("Let File Explorer, or the copy program you use with it, paste here?"), Words.Get("Paste with File Explorer"))) return;
                try { new ExplorerFolder(folder).Paste(sequence); }
                catch (Exception ex) { main.Toast(CopyStatus.Sentence(ex.GetBaseException().Message), kind: NoteKind.Failure); }
                return;
            }
            if (Takes && !Settings.Current.PasteInWindow)
            {
                if (await TransferHere.Run(main, page, paths, folder, move, landed) && move) FilesOut.Moved(sequence);
                return;
            }
            var frame = new WindowInteropHelper(main).Handle;
            await Follow(main, folder, () =>
            {
                var work = new Work { Worker = ExplorerPaste.Launch(new ExplorerFolder(folder), sequence, frame, false, null) };
                work.SetPaths(paths, folder, move);
                if (move) FolderWatch.LetGo(paths);
                return work;
            }, () => Landed(landed, paths, folder));
        }

        // (beside themselves they come under names that only the program that pastes knows)
        static void Landed(Action<List<string>> landed, string[] pasted, string folder)
        {
            var names = pasted.Where(path => !Controls.FilePanel.Same(FileTree.FolderOf(path), folder)).Select(FileTree.NameIn).ToList();
            if (names.Count > 0) landed?.Invoke(names);
        }

        // The panel something was pasted in: what came is picked there.
        static Controls.FilePanel Panel(MainWindow main, string folder) =>
            (main.ViewHost.Content as CommanderView)?.Current is { Finds: false } panel && Controls.FilePanel.Same(panel.Folder, folder) ? panel : null;

        /// <summary>The picture or the text the clipboard holds, as a new file in this folder.</summary>
        /// <param name="then">Told its name, once it is there.</param>
        internal static async Task AsFile(MainWindow main, string folder, Action<string> then)
        {
            if (ReadOnly(main, folder)) return;
            Action<string> write;
            string ending;
            try { (write, ending) = Content(V.CopiedData()); }
            catch (Exception ex)    // (a picture of any size and kind can be there)
            {
                main.Toast(CopyStatus.Sentence(ex.Message), kind: NoteKind.Failure);
                return;
            }
            if (write == null) return;
            string locked = await Locked(folder, null, false), room = null;
            if (locked != null && (room = Room(main, folder, locked)) == null) return;
            string first = DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", System.Globalization.CultureInfo.InvariantCulture), name = first + ending;
            string failed = await Task.Run(() =>
            {
                for (int i = 2; File.Exists(FileTree.Join(folder, name)); i++) name = first + " (" + i + ")" + ending;
                long size = -1;
                string why = NewFolderDialog.Cannot(FileTree.Join(folder, name)) ?? NewFolderDialog.Make(FileTree.Join(room ?? folder, name), path =>
                {
                    using (new FileStream(path, FileMode.CreateNew)) { }    // (the name is its own from here on)
                    try { write(path); }
                    catch (Exception ex)
                    {
                        File.Delete(path);
                        if (ex is IOException or UnauthorizedAccessException) throw;
                        throw new IOException(ex.Message, ex);
                    }
                    size = new FileInfo(path).Length;
                });
                if (why == null && room == null) Actions.NoteMade(FileTree.Join(folder, name), size);
                return why;
            });
            if (failed != null) main.Toast(failed, kind: NoteKind.Failure);
            if (room != null) await Settle(main, room, folder, locked, "Paste", names => then(names[0]));
            if (failed != null || room != null) return;
            then(name);
            main.RefreshAfterFileChanges(new[] { FileTree.Join(folder, name) });
        }

        /// <summary>What writes the picture or the text to a file, and what the name of that ends in.</summary>
        internal static (Action<string> Write, string Ending) Content(System.Windows.IDataObject data)
        {
            // (as it was copied, with what can be seen through; the other picture says nothing true of that)
            if (data?.GetData("PNG") is MemoryStream { Length: > 0 } png) return (path => File.WriteAllBytes(path, png.ToArray()), ".png");
            if (data?.GetData(System.Windows.DataFormats.Bitmap, true) is BitmapSource image)
            {
                var copy = new WriteableBitmap(new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0));
                copy.Freeze();
                return (path => ExploreView.WritePng(copy, path), ".png");
            }
            return data?.GetData(System.Windows.DataFormats.UnicodeText, true) is string { Length: > 0 } text ? (path => File.WriteAllText(path, text), ".txt") : default;
        }

        /// <summary>Whether files can be handed over: copied here, or by the program that pastes, where that is asked for and there.</summary>
        internal static bool Takes =>
#if TESTS
            Started != null ||
#endif
            !Settings.Current.PasteInWindow || Path.GetFileName(ShellIntegration.PasteProgram(ShellIntegration.ExePath)) is string name &&
#if HOSTED_DESKTOP
            name.Length > 0;
#else
            name.Equals("SpaceTideHelper.exe", StringComparison.OrdinalIgnoreCase);
#endif

#if TESTS
        /// <summary>For the checks: the order that would be given (none: a paste) and its folder.  No program is started.</summary>
        internal static Action<string, string> Started;
        /// <summary>... but what is dropped in the program is copied, as that needs no other program (--walk).</summary>
        internal static bool Really;
        /// <summary>For the checks: does what Windows would give the rights for, and says whether all of it was done.</summary>
        internal static Func<string[], string, bool, CopyPlan.Earlier, (bool Whole, CopyPlan.Report Said)> WithRights;
#endif

        /// <summary>What only administrators may change when this is copied or moved into the folder, or null.</summary>
        internal static Task<string> Locked(string folder, string[] paths, bool move, Func<bool> foldersOnly = null) =>
            Task.Run(() => new ExplorerFolder(folder).NeedsAdministrator(() => paths, move, foldersOnly));

        /// <summary>Whether SpaceTide can do it with administrator rights: the program that pastes is there, and finds these items with them.</summary>
        internal static bool CanAsk(string[] paths, string folder) =>
#if TESTS
            Started != null || WithRights != null ||
#endif
#if HOSTED_DESKTOP
            OsVersion.Build >= 19041 && File.Exists(Path.Combine(Path.GetDirectoryName(ShellIntegration.ExePath), "SpaceTide.Transfer.dll")) &&
#else
            Path.GetFileName(ShellIntegration.PasteProgram(ShellIntegration.ExePath)).Equals("SpaceTideHelper.exe", StringComparison.OrdinalIgnoreCase) &&
#endif
            Elevation.Sees(paths.Append(folder).Append(Path.GetTempPath()));   // (the list of them lies there)

        /// <summary>Copies or moves with administrator rights. Windows asks for them, and gives them to the program that pastes,
        /// in a window of its own, for this one transfer; this window stays without.</summary>
        /// <param name="locked">What needs them.</param>
        /// <param name="rest">What a run did before this one, which takes the rest.</param>
        /// <param name="said">Given what it did and what it left, where it says so.</param>
        /// <param name="answer">What the button says; without it, Copy or Move.</param>
        /// <returns>Whether all of it was done, or null if it did not start: the user said no, for one.</returns>
        internal static async Task<bool?> AsAdministrator(MainWindow main, string[] paths, string folder, bool move, string locked, bool? verify = null, Action<List<string>> landed = null,
            CopyPlan.Earlier rest = null, Action<CopyPlan.Report> said = null, string answer = null)
        {
#if TESTS
            if (Started != null) { Started("administrator " + (move ? "move " : "copy ") + string.Join("|", paths), folder); return null; }
#endif
            string into = await Task.Run(() => CopyRun.FolderId(folder)), asks = Elevation.WindowsAsks ? "\n\n" + Words.Get("Windows will ask for your permission.") : "";
            if (!Dialogs.Confirm(main, Words.Get("Needs administrator rights."), locked + asks, Words.Get(answer ?? (move ? "Move" : "Copy")))) return null;
#if TESTS
            if (WithRights != null)
            {
                var done = await Task.Run(() => WithRights(paths, folder, move, rest));
                said?.Invoke(done.Said);
                Landed(landed, paths, folder);
                if (landed != null) main.RefreshAfterFileChanges(paths.Select(path => FileTree.Join(folder, FileTree.NameIn(path))).ToArray());
                return done.Whole;
            }
#endif
            return await Hand(main, paths, folder, move, verify, administrator: true, landed, rest, into, said);
        }

        /// <summary>A temporary folder for what is new in one that only administrators may change: it is made there, and comes with <see cref="Settle"/>.
        /// Null where SpaceTide cannot ask for the rights; the window says so.</summary>
        internal static string Room(MainWindow main, string folder, string locked)
        {
            if (!CanAsk(Array.Empty<string>(), folder)) Lacks(main, locked);
            else if (IgnoredPaths.Current.Hides(Path.GetTempPath()))
                main.Toast(Words.Get(IgnoredPaths.Reason) + "\n" + Path.GetTempPath(), kind: NoteKind.Problem);
            else
            {
                try { return ZipOut.Room(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    main.Toast(CopyStatus.Sentence(ex.Message), kind: NoteKind.Failure);
                }
            }
            return null;
        }

        // A separate paste can outlive this window. Until it has taken the temporary files, keep them here too.
        internal static int Settling { get; private set; }

        /// <summary>Copies what is in the temporary folder to its place, with administrator rights, and takes that folder away.</summary>
        /// <param name="answer">What the button of the question says.</param>
        /// <param name="then">Told the names, once they are there.</param>
        /// <returns>Whether all of it is there.</returns>
        internal static async Task<bool> Settle(MainWindow main, string room, string folder, string locked, string answer, Action<List<string>> then)
        {
            Settling++;
            try
            {
                var made = new DirectoryInfo(room).GetFileSystemInfos().Select(item => FileTree.Join(room, item.Name)).ToArray();
                if (made.Length == 0 || main.IsClosed || await AsAdministrator(main, made, folder, false, locked, landed: then, answer: answer) != true) return false;
                if (!main.IsClosed) main.PassUndo();
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!main.IsClosed) main.Toast(CopyStatus.Sentence(ex.Message), kind: NoteKind.Failure);
                return false;
            }
            finally
            {
                Settling--;
                await Task.Run(() => ZipOut.Drop(room));
            }
        }

        static void Lacks(MainWindow main, string locked) =>
            main.Toast(Words.Get("Needs administrator rights.") + " " + locked, Words.Get("Restart as administrator"), main.RestartAsAdmin, kind: NoteKind.Problem);

        internal static bool ReadOnly(MainWindow main, string folder)
        {
            if (!Wsl.ReadOnly(folder)) return false;
            main.Toast(Words.Get(Wsl.ReadOnlyNote));
            return true;
        }

        internal static async Task Give(MainWindow main, string[] paths, string folder, bool move)
        {
            if (ReadOnly(main, folder)) return;
            string page = main.CurrentPage;
            using var linux = main.ReadLinux(paths);
            if (linux != null && !await linux.Ready(move)) return;
            using var held = DropMark.Held(paths);
            if (await Locked(folder, paths, move) is { } locked)
            {
                if (CanAsk(paths, folder)) await AsAdministrator(main, paths, folder, move, locked);
                else Lacks(main, locked);
                return;
            }
#if TESTS
            if (Started != null && (!Really || Settings.Current.PasteInWindow)) { Started((move ? "move " : "copy ") + string.Join("|", paths), folder); return; }
#endif
            if (!Settings.Current.PasteInWindow)
            {
                await TransferHere.Run(main, page, paths, folder, move);
                return;
            }
            await Hand(main, paths, folder, move);
        }

        /// <summary>The program that pastes copies or moves them, in a window of its own.</summary>
        static Task<bool?> Hand(MainWindow main, string[] paths, string folder, bool move, bool? verify = null, bool administrator = false, Action<List<string>> landed = null,
            CopyPlan.Earlier rest = null, string into = "", Action<CopyPlan.Report> said = null)
        {
            var frame = new WindowInteropHelper(main).Handle;
            return Follow(main, folder, () =>
            {
                var work = new Work { Files = new HandedFiles(paths, rest) };
                work.SetPaths(paths, folder, move, rest);
                if (move) FolderWatch.LetGo(paths);
                Settings.Current.WaitForSave();   // (the helper reads them)
                try
                {
                    work.Worker = ExplorerPaste.Hand(work.Files.Order(folder, move) + (said == null ? "" : work.Listen()), frame, verify, administrator, into);
                    if (work.Worker != null && administrator) ZipOut.KeepForPaste(paths[0], work.Worker.Id);
                }
                catch
                {
                    work.Dispose();
                    throw;
                }
                return work;
            }, () => Landed(landed, paths, folder), administrator, said);
        }

        /// <param name="mayBeNew">The folder need not be there: the program makes it.</param>
        /// <returns>Whether all of it was done, or null if it did not start.</returns>
        static async Task<bool?> Follow(MainWindow main, string folder, Func<Work> start, Action ended, bool mayBeNew = false, Action<CopyPlan.Report> said = null)
        {
            Work work;
            try
            {
                work = await Task.Run(() => mayBeNew || Directory.Exists(folder) ? start() : throw new DirectoryNotFoundException());
            }
            catch (Exception ex) when (ex is Win32Exception || ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                main.Toast(string.Format(Words.Get("Could not open {0}"), folder) + (ex is DirectoryNotFoundException ? "" : ": " + Words.Get(ex.Message)), kind: NoteKind.Problem);
                return null;
            }
            if (work.Worker == null)   // (no rights were given)
            {
                work.Dispose();
                return null;
            }
            Running.Add(work);
            await Ended(work.Worker);
            Running.Remove(work);
            bool whole = work.Worker.ExitCode == 0;
            if (work.Left != null && await work.Said() is { } report) said(report);
            work.Dispose();
            if (main.IsClosed) return whole;
            MovedAway.Look(main);
            ended();
            main.RefreshAfterFileChanges(work.Changed, work.Trees);
            return whole;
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
            foreach (var work in Running) work.Files?.Dispose();
        }

        /// <summary>The window is used again while files are still copied, or their report is still open: what is there so far is shown.</summary>
        internal static void Look(MainWindow main)
        {
            foreach (var work in Running) main.RefreshIfQuick(work.Changed);
        }
    }
}
