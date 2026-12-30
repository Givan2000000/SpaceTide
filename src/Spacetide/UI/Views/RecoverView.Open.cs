using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Recover;

namespace Spacetide.UI.Views
{
    // A deleted file in its own program, before it is restored. A program needs a file it can open: a copy is written to a drive
    // that is not searched, as nothing may be written where deleted files are looked for, and goes when the page is left.
    public partial class RecoverView
    {
        const string CopiesFolder = "SpaceTide temporary copies";
        const long LeaveFree = 1L << 30;

        static bool _saidCopy;
        static readonly HashSet<string> _homes = new HashSet<string>();     // folders of copies made since the start that are still there

        readonly Dictionary<object, string> _copies = new Dictionary<object, string>();
        string _home;
        bool _opening;
        int _opened;
        Action<string> _launch = Actions.Open;      // (the page's own check opens nothing)

        /// <summary>Documents, pictures, sound and film: nothing that would run.</summary>
        static bool CanOpen(RecoverRow row) => !row.IsFolder && FileTypes.OfName(row.Name) is FileCategory.Documents or FileCategory.Images or FileCategory.Audio or FileCategory.Video &&
            (RecoverStates.Complete(row.State) || RecoverStates.Partial(row.State) || RecoverStates.Saved(row.State) || row.State == RecoverState.InBin && row.BinItem.Note != null);

        /// <summary>False: there is no drive the copy could go to.</summary>
        async Task<bool> OpenInProgram(RecoverRow row)
        {
#if TESTS
            if (_demo) return false;
#endif
            if (row.Saved != null)
            {
                _launch(row.Saved);
                return true;
            }
            if (_opening) return true;      // (a second double click, while the first still reads)
            object key = row.State == RecoverState.InBin ? BinKey(row) : (object)(row.Source, row.Key);
            if (_copies.TryGetValue(key, out string path) && File.Exists(path))
            {
                _launch(path);
                return true;
            }
            if (RestoreRefused() is { } reason)
            {
                if (_preview != null) return false;
                _main.Toast(reason);
                return true;
            }
            _opening = true;
            var opening = BetweenChecks(async () =>
            {
                string home = await Task.Run(() => PlaceForCopy(row.Bytes));
                if (home == null) return NoPlace;
                _home = home;
                lock (_homes) _homes.Add(home);
                return await CopyFor(row, home);
            });
            _work = opening;
            UpdateBar();
            try { path = await opening; }
            finally
            {
                _opening = false;
                UpdateWriteHold();
                UpdateBar();
            }
            if (path == NoPlace) return false;
            if (_detached || path == Stopped) return true;
            if (path == null)
            {
                _main.Toast(string.Format(Words.Get("Could not open {0}"), row.Name), kind: NoteKind.Problem);
                return true;
            }
            _copies[key] = path;
            _launch(path);
            if (!_saidCopy) _main.Toast(Words.Get("This is a temporary copy. Restore the file to keep it."));
            _saidCopy = true;
            return true;
        }

        const string Stopped = "", NoPlace = "?";

        /// <summary>The copy, read-only so that nobody changes what will be gone; null: it could not be read or written.</summary>
        async Task<string> CopyFor(RecoverRow row, string home)
        {
            string says = string.Format(Words.Get("Opening {0}"), row.Name);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            using var loading = Loading.Begin(this, says, report: false, delayBar: true);
            var clock = Stopwatch.StartNew();
            long told = 0;
            bool done = false;
            void Wrote(long bytes)
            {
                stop.Token.ThrowIfCancellationRequested();
                long now = clock.ElapsedMilliseconds;
                if (now < 300 || now - told < 100) return;
                told = now;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    double share = bytes < 0 ? -1 : Math.Min(1, bytes / (double)Math.Max(1, row.Bytes));
                    if (!done) _main.ShowToolActivity(this, "recover", says, stop.Cancel, stop.IsCancellationRequested, operation: "open", fraction: share);
                    if (!done) loading.Report(share);
                }), DispatcherPriority.Background);
            }
            var (found, free) = (row.Source?.Search, row.Source?.Free);
            Recovery.Outcome known = null;
            row.Source?.Outcomes.TryGetValue(row.Key, out known);
            string folder = Path.Combine(home, (++_opened).ToString());
            try
            {
                return await Task.Run(() =>
                {
                    Directory.CreateDirectory(folder);
                    bool whole = false;
                    try
                    {
                        string path = Path.Combine(folder, row.Name);
                        if (row.State == RecoverState.InBin) CopyItem(row.BinItem.Data, path, Wrote);
                        else
                        {
                            string made = WriteTo(folder, row, found, free, (cluster, count, into) =>
                            {
                                stop.Token.ThrowIfCancellationRequested();
                                return found.Read(cluster, count, into);
                            }, true, Wrote, known).Path;
                            if (made == null) return null;
                            // (restoring makes the folders again it was in: a program may not follow a path that long)
                            path = Path.Combine(folder, Path.GetFileName(made));
                            if (!string.Equals(path, made, StringComparison.OrdinalIgnoreCase)) File.Move(Organizer.Long(made), Organizer.Long(path));
                        }
                        File.SetAttributes(Organizer.Long(path), FileAttributes.ReadOnly);
                        whole = true;
                        return path;
                    }
                    finally { if (!whole) Directory.Delete(Organizer.Long(folder), true); }     // (what was written of it before a stop or an error)
                });
            }
            catch (OperationCanceledException) { return Stopped; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is ArgumentException || ex is NotSupportedException) { return null; }
            finally
            {
                done = true;
                if (!_detached) _main.ShowToolActivity(this, "recover", null, operation: "open");
            }
        }

        static void CopyItem(string from, string to, Action<long> wrote)
        {
            using var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            using var copy = new FileStream(Organizer.Long(to), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16);
            var buffer = new byte[1 << 20];
            long bytes = 0;
            for (int n; (n = source.Read(buffer, 0, buffer.Length)) > 0; wrote(bytes += n)) copy.Write(buffer, 0, n);
        }

        static IEnumerable<VolumeInfo> BuiltIn() => VolumeInfo.GetAll(localOnly: true).Where(drive => drive.IsReady && drive.Kind == DriveKind.Fixed && drive.BusType != "USB");

        /// <summary>The folder for copies: Windows' own for such files, or one on another built-in drive with room for it.</summary>
        string PlaceForCopy(long bytes)
        {
            bool Taken(string folder) => IsSourceDrive(folder) || AppData.IsHeld(folder);
            // (a partial file is written twice: as it is, and from the parts that are whole)
            long needed = 2 * bytes + LeaveFree;
            bool Fits(string folder) => !Taken(folder) && Native.GetDiskFreeSpaceExW(VolumeInfo.GetVolumeRoot(folder), out ulong room, out _, out _) && room > (ulong)needed;
            if (_home != null && Fits(_home)) return _home;
            string root = new[] { Path.GetTempPath() }.FirstOrDefault(Fits) ??
                BuiltIn().OrderBy(drive => drive.SeekPenalty == true).ThenByDescending(drive => drive.FreeBytes).Select(drive => drive.Root).FirstOrDefault(Fits);
            if (root == null) return null;
            return Path.Combine(root, CopiesFolder, Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        }

        /// <summary>The files of another search are other files.</summary>
        void ForgetCopies()
        {
            if (_home is not { } home) return;
            _home = null;
            _copies.Clear();
            Task.Run(() => DropCopies(new[] { home }));
        }

        internal static string[] Homes() { lock (_homes) return _homes.ToArray(); }

        /// <summary>Copies of a SpaceTide that ended before it could delete them. They can only be where <see cref="PlaceForCopy"/> puts them.</summary>
        static IEnumerable<string> LeftBehind()
        {
            using var own = Process.GetCurrentProcess();
            bool Ended(string home)
            {
                var parts = Path.GetFileName(home).Split('-');
                if (parts.Length != 2 || parts[1].Length != 8 || !int.TryParse(parts[0], out int id) || id == own.Id) return false;
                try { using var maker = Process.GetProcessById(id); return maker.ProcessName != own.ProcessName; }
                catch (ArgumentException) { return true; }
                catch (InvalidOperationException) { return true; }
            }
            foreach (string root in BuiltIn().Select(drive => drive.Root).Prepend(Path.GetTempPath()))
            {
                string[] homes;
                try { homes = Directory.GetDirectories(Path.Combine(root, CopiesFolder)); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { continue; }
                foreach (string home in homes.Where(Ended)) yield return home;
            }
        }

        /// <summary>Deletes the copies again. One that is still open in a program stays, and goes the next time.</summary>
        internal static void DropCopies(IEnumerable<string> homes)
        {
            foreach (string home in homes)
                if (Delete(home))
                    lock (_homes) _homes.Remove(home);
        }

        static bool Delete(string home)
        {
            string parent = Path.GetDirectoryName(home);
            bool all = true;
            try
            {
                if (AppData.IsHeld(home)) return false;
                if (!Directory.Exists(home)) return true;
                foreach (string file in Directory.GetFiles(Organizer.Long(home), "*", SearchOption.AllDirectories))
                    try
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { all = false; }
                if (!all) return false;
                Directory.Delete(Organizer.Long(home), true);
                if (Directory.GetFileSystemEntries(parent).Length == 0) Directory.Delete(parent);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }
    }
}
