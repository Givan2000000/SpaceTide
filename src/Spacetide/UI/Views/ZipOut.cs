using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>Files out of a ZIP file: into a folder, or as temporary copies for whatever needs them on a drive.</summary>
    internal static class ZipOut
    {
        // ------------------------------------------------------------------ into a folder

        /// <summary>Unpacks these into a folder: beside each other in one of their own first, and in their place only once they are whole.</summary>
        /// <param name="into">A new folder in it they go into; null for the folder itself.</param>
        internal static Task Copy(MainWindow main, FrameworkElement page, string[] paths, string folder, string into = null)
        {
            string file = FarFolder.FileOf(paths[0]);
            int files = 0;
            bool FoldersOnly()
            {
                if (into != null) return true;
                if (ServerFolder.Is(file)) return false;
                try { return PackedFolder.Open(file, default).FoldersOnly(paths); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
            }
            return Work(main, page, paths, "Copying from {0}", ServerFolder.ServerOf(file) ?? FileTree.NameIn(file), folder, (total, wrote, part, token) =>
            {
                var zip = FarFolder.Open(file, token);
                total(zip.SizeOf(paths));
                files = zip.FilesOf(paths);
                Directory.CreateDirectory(part);
                var failed = zip.Unpack(paths, part, wrote, token);
                files = Math.Max(0, files - failed.Count + zip.Uncounted);
                return (failed, into != null ? new[] { (part, into) } : Array.ConvertAll(paths, path => (FileTree.Join(part, Named(path)), Named(path))));
            }, (made, done) =>
            {
                if (made.Count == 0) return;
                done.Files = files;
                CopyHistory.Record(done, paths, into != null ? made[0] : folder, ServerFolder.Is(file) ? CopyHistory.Server : CopyHistory.Archive, 0, done.Copying);
            }, server: file, foldersOnly: FoldersOnly);
        }

        internal static string ArchiveName(string beside, string name, bool folder)
        {
            // A drive's display label can include "(C:)", which cannot be part of a file name.
            if (name == null) name = ExploreView.ShortName(beside).TrimEnd('\\', ':');
            else if (!folder) Organizer.Split(name, out name, out _);
            const int room = Organizer.MaxName - 4;
            if (name.Length > room) name = name.Substring(0, char.IsHighSurrogate(name[room - 1]) ? room - 1 : room);
            return name + ".zip";
        }

        /// <summary>Makes a ZIP file of these beside them.</summary>
        internal static Task Make(MainWindow main, FrameworkElement page, string[] paths, string folder, string name) =>
            Work(main, page, paths, "Making {0}", name, folder, (total, read, part, token) =>
            {
                var zip = new ZipMaker(paths, token);
                total(zip.Bytes);
                zip.Write(part, read, token);
                return (zip.Failed, new[] { (part, name) });
            }, (made, done) => made.ForEach(path => Actions.NoteMade(path, new FileInfo(Organizer.Long(path)).Length)), then: made => (page as CommanderView)?.Current.GoTo(FileTree.NameIn(made)));

        /// <summary>Copies these to a folder of a server.</summary>
        internal static Task Send(MainWindow main, FrameworkElement page, string[] paths, string folder)
        {
            int files = 0;
            return Work(main, page, paths, "Copying to {0}", FilePanel.NameOf(folder), folder, (total, sent, part, token) =>
            {
                var (failed, there) = ServerFolder.Take(paths, folder, total, sent, token, () => Interlocked.Increment(ref files));
                return (failed, Array.ConvertAll(there, name => ((string)null, name)));
            }, (made, done) =>
            {
                // (stopped halfway, what had arrived by then is there)
                if (made.Count == 0 && files == 0) return;
                done.Files = files;
                CopyHistory.Record(done, paths, folder, CopyHistory.Server, 0, done.Copying);
            }, server: folder);
        }

        /// <summary>Told how much there is to do and how much was done, and where to put it; returns what failed, and what goes where under which name.</summary>
        delegate (List<(string Name, string Why)> Failed, (string From, string Name)[] Made) Job(Action<long> total, Action<long> done, string part, CancellationToken token);

        /// <param name="server">Where the files come from or go to, if that is a server.</param>
        /// <param name="note">Writes down what was made, for the action log: how much, how long it took, what failed and whether it was stopped.</param>
        static async Task Work(MainWindow main, FrameworkElement page, string[] paths, string says, string name, string folder, Job job, Action<List<string>, CopyResult> note, Action<string> then = null, string server = null, Func<bool> foldersOnly = null)
        {
            if (PasteHere.ReadOnly(main, folder)) return;
            using var linux = main.ReadLinux(paths);
            if (linux != null && !await linux.Ready()) return;
            says = string.Format(Words.Get(says), name);
            string locked = ServerFolder.Is(folder) ? null : await PasteHere.Locked(folder, null, false, foldersOnly), room = null;
            if (locked != null && (room = PasteHere.Room(main, folder, locked)) == null) return;
            string key = "zip" + Interlocked.Increment(ref _count);
            using var stop = new CancellationTokenSource();
            var pause = new WorkPause();
            var watch = Stopwatch.StartNew();
            long all = 0, done = 0;
            void Show() => main.ShowToolActivity(page, "commander", ServerFolder.Waits(server) ? Words.Get("Connecting…") : says, stop.Cancel, stop.IsCancellationRequested, key, all > 0 ? Math.Min(1, Interlocked.Read(ref done) / (double)all) : -1, pause: pause);
            var clock = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (s, e) => Show(), page.Dispatcher);
            var made = new List<string>();
            var failed = new List<(string Name, string Why)>();
            string problem = null;
            try
            {
                Show();
                if (ServerFolder.Is(folder))
                {
                    // (what is not whole there is taken away again by the one who sends)
                    (string From, string Name)[] there;
                    (failed, there) = await Task.Run(() => WorkPause.Run(pause, () => job(bytes => Interlocked.Exchange(ref all, bytes), bytes => Interlocked.Add(ref done, bytes), null, stop.Token)));
                    made.AddRange(there.Select(one => FileTree.Join(folder, one.Name)));
                }
                else problem = await Task.Run(() => WorkPause.Run(pause, () => NewFolderDialog.Cannot(FileTree.Join(folder, "_")) ?? NewFolderDialog.Make(FileTree.Join(room ?? folder, ".~" + Guid.NewGuid().ToString("N") + Core.Copy.CopyRun.PartEnding), part =>
                {
                    try
                    {
                        (string From, string Name)[] ready;
                        (failed, ready) = job(bytes =>
                        {
                            Interlocked.Exchange(ref all, bytes);
                            if (Native.GetDiskFreeSpaceExW(room ?? folder, out ulong free, out _, out _) && (ulong)bytes > free) throw new IOException(Words.Get("Not enough free space"));
                        }, bytes => Interlocked.Add(ref done, bytes), part, stop.Token);
                        foreach (var (from, called) in ready)
                        {
                            WorkPause.Point(stop.Token);
                            stop.Token.ThrowIfCancellationRequested();
                            string at = Organizer.Long(from), to = Free(folder, called, room);
                            if (Directory.Exists(at)) Directory.Move(at, Organizer.Long(to));
                            else if (File.Exists(at)) File.Move(at, Organizer.Long(to));
                            else continue;
                            made.Add(to);
                        }
                    }
                    finally
                    {
                        if (Directory.Exists(part)) Directory.Delete(part, true);
                        else File.Delete(part);
                    }
                })));
            }
            catch (OperationCanceledException) { }
            catch (IOException ex) { problem = CopyStatus.Sentence(ex.Message); }
            finally
            {
                clock.Stop();
                main.ShowToolActivity(page, "commander", null, operation: key);
            }
            if (room != null)
            {
                // (stopped halfway, nothing of it comes; what comes is noted by the program that gets the rights)
                if (stop.IsCancellationRequested) await Task.Run(() => Drop(room));
                bool there = !stop.IsCancellationRequested && await PasteHere.Settle(main, room, folder, locked, "Copy", null);
                made = there ? made.ConvertAll(path => FileTree.Join(folder, path.Substring(room.Length + 1))) : new List<string>();
            }
            var result = new CopyResult { Bytes = Interlocked.Read(ref done), Failed = failed.Count, Stopped = stop.IsCancellationRequested, Copying = watch.Elapsed - pause.Held };
            if (room == null) await Task.Run(() => note(made, result));
            if (ServerFolder.Is(folder)) (page as CommanderView)?.FilesChanged(new[] { folder });     // (also where it was stopped halfway)
            else if (made.Count > 0) main.RefreshAfterFileChanges(made);
            if (main.IsClosed) return;
            if (made.Count > 0 && room == null) main.PassUndo();
            if (failed.Count > 0) problem = Reasons(failed);
            if (problem != null) Missed(main, made.Count == 0, problem);
            else if (made.Count > 0) main.Toast(string.Format(Words.Get("Saved to {0}"), FilePanel.NameOf(folder)), kind: NoteKind.Done);
            if (made.Count > 0) then?.Invoke(made[0]);
        }

        static string Reasons(List<(string Name, string Why)> failed) =>
            string.Join("\n", failed.Take(3).Select(one => one.Name + ": " + CopyStatus.Reason(one.Why))) + (failed.Count > 3 ? "\n" + string.Format(Words.Get("{0} more"), (failed.Count - 3).ToString("N0")) : "");

        static void Missed(MainWindow main, bool all, string why) =>
            main.Toast((all ? Words.Get("Nothing was copied") : Words.Get("Not everything was copied")) + "\n" + why, kind: NoteKind.Failure);

        // (a server has names that Windows does not allow)
        static string Named(string path) => ZipFolder.Named(FileTree.NameIn(path)) ?? "_";

        // (what is there stays: the new one has a number)
        /// <param name="room">Where it is made for now, if not in the folder: its name is free in both.</param>
        internal static string Free(string folder, string name, string room = null)
        {
            bool Taken(string one) => Organizer.There(Organizer.Long(FileTree.Join(folder, one))) || room != null && Organizer.There(Organizer.Long(FileTree.Join(room, one)));
            string free = name;
            if (Taken(name))
            {
                int last = name.LastIndexOf('\\') + 1;
                Organizer.Split(name.Substring(last), out string stem, out string ending);
                for (int n = 2; Taken(free); n++) free = name.Substring(0, last) + CopyPlan.WithNumber(stem, n, ending);
            }
            return FileTree.Join(room ?? folder, free);
        }

        // ------------------------------------------------------------------ temporary copies

        // A temporary file left open by another app can outlive this process and its number.
        const string Copies = CopyHistory.Temporary;
        static readonly string Home = Path.Combine(Path.GetTempPath(), Copies + Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        static readonly Dictionary<string, string> _real = new Dictionary<string, string>(StringComparer.Ordinal);
        static int _count, _tidied;

        /// <summary>Where these will be once <see cref="Unpack"/> has put them there.</summary>
        internal static string[] Places(string[] paths)
        {
            string home = Path.Combine(Home, Interlocked.Increment(ref _count).ToString());
            return Array.ConvertAll(paths, path => FileTree.Join(home, Named(path)));
        }

        /// <summary>A new temporary folder.</summary>
        internal static string Room()
        {
            string room = Path.Combine(Home, Interlocked.Increment(ref _count).ToString());
            Directory.CreateDirectory(room);
            if (Interlocked.Exchange(ref _tidied, 1) == 0) Task.Run(DropLeft);
            return room;
        }

        // The paste window can still be waiting for its turn, with none of the source files open yet.
        internal static void KeepForPaste(string source, int process)
        {
            if (!PathScope.IsUnder(source, Home)) return;
            try { using var mark = new FileStream(Path.Combine(Home, process + ".paste"), FileMode.CreateNew, FileAccess.Write); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        /// <returns>What could not be copied, each with why.</returns>
        internal static List<(string Name, string Why)> Unpack(string[] paths, string[] places, CancellationToken token = default)
        {
            string home = FileTree.FolderOf(places[0]);
            if (Directory.Exists(home)) return new List<(string, string)>();
            Directory.CreateDirectory(home);
            if (Interlocked.Exchange(ref _tidied, 1) == 0) Task.Run(DropLeft);
            return FarFolder.Open(FarFolder.FileOf(paths[0]), token).Unpack(paths, home, bytes => { }, token);
        }

        static string[] There(string[] places) => Array.FindAll(places, place => File.Exists(Organizer.Long(place)) || Directory.Exists(Organizer.Long(place)));

        /// <summary>The same while the window can be used, for a caller that has to wait (another program that asks for the files).</summary>
        /// <returns>Those that are there now; the window says why others are not.</returns>
        internal static string[] UnpackNow(string[] paths, string[] places)
        {
            var frame = new DispatcherFrame();
            var work = Task.Run(() => Unpack(paths, places));
            work.ContinueWith(all => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            var there = There(places);
            string why = work.Exception is { } ex ? CopyStatus.Sentence(ex.InnerException.Message) : work.Result.Count > 0 ? Reasons(work.Result) : null;
            if (why != null && Application.Current?.MainWindow is MainWindow { IsClosed: false } main) Missed(main, there.Length == 0, why);
            return there;
        }

        /// <summary>A file on a drive with the contents of this one, which may be in a ZIP file; null for one that is large.  Not for the window's own thread.</summary>
        internal static string Real(string path, long most = long.MaxValue)
        {
            if (FarFolder.FileOf(path) is not { } file) return path;
            var (from, paths) = (FarFolder.Open(file, default), new[] { path });
            string key = path + "|" + from.Stamp(paths);
            lock (_real)
            {
                if (_real.TryGetValue(key, out string real))
                {
                    var cached = new FileInfo(Organizer.Long(real));
                    if (cached.Exists) return cached.Length > most ? null : real;
                }
                if (from.SizeOf(paths) > most) return null;
                var places = Places(paths);
                var failed = Unpack(paths, places);
                if (File.Exists(places[0])) return _real[key] = places[0];
                return failed.Count == 0 ? null : throw new IOException(failed[0].Why);
            }
        }

        /// <summary>Opens a file of a ZIP file with its app.</summary>
        internal static async void Open(MainWindow main, FrameworkElement page, string path)
        {
            using var busy = Loading.Begin(page, string.Format(Words.Get("Opening {0}"), FileTree.NameIn(path)), report: false, delayBar: true);
            string real = null, why = null;
            try { real = await Task.Run(() => Real(path)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { why = CopyStatus.Sentence(ex.Message); }
            if (main.IsClosed) return;
            if (real == null) main.Toast(string.Format(Words.Get("Could not open {0}"), FileTree.NameIn(path)) + (why == null ? "" : ": " + why), kind: NoteKind.Failure);
            else
            {
                Actions.Open(real);
                main.Toast(Words.Get("This is a temporary copy. Copy the file to a folder to keep changes."));
            }
        }

        /// <summary>Puts copies of these on the clipboard.</summary>
        internal static async void Offer(MainWindow main, FrameworkElement page, string[] paths)
        {
            using var busy = Loading.Begin(page, string.Format(Words.Get("Copying from {0}"), FileTree.NameIn(FarFolder.FileOf(paths[0]))), report: false, delayBar: true);
            var places = Places(paths);
            List<(string Name, string Why)> failed;
            try { failed = await Task.Run(() => Unpack(paths, places)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                main.Toast(CopyStatus.Sentence(ex.Message), kind: NoteKind.Failure);
                return;
            }
            if (main.IsClosed) return;
            places = There(places);
            if (failed.Count > 0) Missed(main, places.Length == 0, Reasons(failed));
            Actions.CopyFiles(places, main);
        }

        internal static void Clear()
        {
            if (PasteHere.Settling == 0) DropHome(Home);
        }

        static void DropHome(string home)
        {
            try
            {
                if ((File.GetAttributes(home) & FileAttributes.ReparsePoint) != 0) return;
                foreach (string mark in Directory.GetFiles(home, "*.paste"))
                    if (int.TryParse(Path.GetFileNameWithoutExtension(mark), out int id) && !Ended(id, mark)) return;
                Drop(home);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        /// <summary>Copies of a SpaceTide that ended before it could delete them, or while one was open in another program.</summary>
        internal static void DropLeft()
        {
            string[] homes;
            try { homes = Directory.GetDirectories(Path.GetTempPath(), Copies + "*"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
            foreach (string home in homes)
                if (Ended(home)) DropHome(home);
        }

        static bool Ended(string home)
        {
            var parts = Path.GetFileName(home).Substring(Copies.Length).Split('-');
            return parts.Length == 2 && parts[1].Length == 8 && int.TryParse(parts[0], out int id) && Ended(id, home);
        }

        static bool Ended(int id, string item)
        {
            try
            {
                using var maker = Process.GetProcessById(id);
                return maker.StartTime > File.GetCreationTime(item);   // (its number belongs to another program now)
            }
            catch (ArgumentException) { return true; }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }   // (that cannot be told now)
        }

        internal static void Drop(string home)
        {
            try { if (Directory.Exists(home)) Drop(new DirectoryInfo(Organizer.Long(home))); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        /// <returns>False where one stays, as it is open in another program: the others go.</returns>
        static bool Drop(DirectoryInfo folder)
        {
            bool all = true;
            foreach (var item in folder.GetFileSystemInfos())
                try
                {
                    if (item is DirectoryInfo inner && (item.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        all &= Drop(inner);
                        continue;
                    }
                    item.Attributes = FileAttributes.Normal;
                    item.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { all = false; }
            if (all) folder.Delete();
            return all;
        }
    }
}
