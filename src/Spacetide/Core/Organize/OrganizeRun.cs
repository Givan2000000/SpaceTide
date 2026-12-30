using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Organize
{
    /// <summary>
    /// Carries out a plan, exactly as previewed, and writes down every step as it is done so that it can be undone.
    /// <list type="bullet">
    /// <item>Before each step, the file is checked again: still there, the same size, its new name still free.  If
    /// anything changed since the preview, the step is skipped; no name is made up that the preview did not show.</item>
    /// <item>On the same drive a file is renamed in place (MoveFileEx, never replacing anything).</item>
    /// <item>To another drive it is copied under a temporary name (CopyFileEx), compared byte for byte, given its
    /// final name, written to the log, and only then removed from where it was.</item>
    /// </list>
    /// The log is a text file per run in the data folder (organize\); <see cref="Undo"/> puts the files back.
    /// </summary>
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    public static partial class OrganizeRun
    {
        public sealed class Progress
        {
            public int Done, Failed, AlreadyBack;
            public long Bytes;                       // copied so far (moves to another drive)
            public volatile string Current = "";
            /// <summary>The record of a run that has begun: what it moved can be undone with it, also when it ends in an error.</summary>
            public volatile string Journal;
            /// <summary>After an undo: each item it put back, by the path it had, to the path it is back at (null: a
            /// copy it removed).</summary>
            public IReadOnlyDictionary<string, string> PutBack = new Dictionary<string, string>();

            /// <summary>The folders an undo changed: those the items were in and those they are back in - all a scan
            /// has to read again, rather than every location it holds.</summary>
            public HashSet<string> Folders()
            {
                var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in PutBack)
                {
                    if (Path.GetDirectoryName(item.Key) is string was) folders.Add(was);
                    if (item.Value != null && Path.GetDirectoryName(item.Value) is string now) folders.Add(now);
                }
                return folders;
            }
        }

        /// <summary>
        /// Any undo, wherever it was started (the Rename page, Settings, the sort dialog): the journal it undid, and each
        /// item put back, by the path it had to the path it is back at. Pages that list such items follow them with
        /// this, without looking for them on the disk. Raised on the thread that undid them.
        /// </summary>
        public static event Action<string, IReadOnlyDictionary<string, string>> Undone;

        /// <summary>Tests: copy, compare and remove even on the same drive (the path a move to another drive takes).</summary>
        internal static bool ForceCopyForTests = false;
#if TESTS
        internal static bool RetainCopyForTests;
        internal static Action AfterCopyForTests, BeforeCopyRecordForTests;
#endif

        public static string LogFolder => Path.Combine(AppData.Dir, "organize");

        /// <summary>Rename and Organize share a history. Two runs can start on the same clock tick, even in separate processes.</summary>
        internal static string NewLogFile(DateTime started) => Path.Combine(LogFolder,
            started.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + ".log");

#if TESTS
        /// <summary>Carries the plan out; returns the log file written (null when nothing was done).</summary>
        public static string Apply(Plan plan, string title, Progress progress, CancellationToken ct)
        {
            if (plan.Problem != null || plan.Order.Count == 0 || ct.IsCancellationRequested) return null;
            return ApplySteps(plan.Order, title, progress, ct);
        }
#endif

        // A large result set can feed the next checked group into the same undo journal.
        internal static string ApplySteps(IEnumerable<Step> steps, string title, Progress progress, CancellationToken ct)
        {
            using var staging = new CopyStaging();
            using (var log = new UndoLog(title, UndoLog.Moves))
            {
                progress.Journal = log.FilePath;
                bool ended = false;   // the record cannot be written any more: nothing else is moved
                foreach (var st in steps)
                {
                    WorkPause.Point(ct);   // between files: the log is written up to here
                    if (ended || ct.IsCancellationRequested) break;
                    if (st.Status != StepStatus.Ready) continue;
                    progress.Current = st.From.Path;
                    try
                    {
                        bool copy = st.CrossDrive || ForceCopyForTests;
                        string why = Check(st, copy);
                        if (why != null)
                        {
                            Fail(st, why, progress);
                            continue;
                        }
                        void PrepareFolders()
                        {
                            foreach (var d in MakeFolders(Path.GetDirectoryName(st.To)))
                            {
                                try { RecordFolder(log, d); }
                                catch (UndoLog.NotWritten)
                                {
                                    RemoveDirectoryW(Organizer.Long(d));   // made a moment ago, and empty
                                    throw;
                                }
                            }
                        }
                        if (!copy)
                        {
                            PrepareFolders();
                            var outcome = Rename.RenameRun.Plain(st.From.Path, st.To, st.From.Size, st.From.Modified, st.From.Created, st.From.FileId,
                                out int err, out var moved);
                            if (outcome == Rename.RenameRun.Outcome.Done)
                            {
                                long id = ((long)moved.IndexHigh << 32) | moved.IndexLow;
                                try { log.Write(Line("move", st, moved.LastWriteTime, moved.CreationTime, id)); }
                                catch (UndoLog.NotWritten ex)
                                {
                                    ended = true;
                                    if (Rename.RenameRun.Plain(st.To, st.From.Path, st.From.Size, moved.LastWriteTime, moved.CreationTime, id, out _) ==
                                        Rename.RenameRun.Outcome.Done) throw;
                                    st.Note = string.Format(UndoLog.NoWayBack, ex.Message);
                                }
                                Succeed(st, progress);
                                continue;
                            }
                            if (err != ERROR_NOT_SAME_DEVICE)
                            {
                                Fail(st, Rename.RenameRun.Why(outcome, err), progress);
                                continue;
                            }
                            // A mount point or subst drive can cross volumes even when the preview expected a rename.
                        }
                        string kept = CopyAcross(st, progress, staging, ct, copy ? (Action)PrepareFolders : null, info =>
                        {
                            log.Write(Line("copy", st, info.LastWriteTime, info.CreationTime, ((long)info.IndexHigh << 32) | info.IndexLow));
                        }, out string error);
                        if (error != null)
                        {
                            Fail(st, error, progress);
                            continue;
                        }
                        if (kept != null)
                        {
                            log.Write("retained");
                            st.Note = kept;
                            st.Locked = Elevation.Lacks(kept);
                        }
                        Succeed(st, progress);
                    }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex)
                    {
                        ended |= ex is UndoLog.NotWritten;
                        Fail(st, ex.Message, progress);
                        st.Locked |= Elevation.Lacks(ex);
                    }
                }
                return log.Finish(ct.IsCancellationRequested, progress.Failed);
            }
        }

        // What became of an item, by what it was.
        internal const string NoFile = "this file no longer exists", NoFolder = "this folder no longer exists";
        const string FileChanged = "this file was changed or replaced since then", FolderChanged = "this folder was changed or replaced since then";

        internal static string NoLonger(bool folder) => folder ? NoFolder : NoFile;

        static string ChangedSince(bool folder) => folder ? FolderChanged : FileChanged;

        /// <summary>Why a step can no longer be done as previewed (null: it can).</summary>
        static string Check(Step st, bool copy)
        {
            var rules = IgnoredPaths.Current;
            if (rules.Hides(st.From.Path) || rules.Hides(st.To)) return IgnoredPaths.Reason;
            if (!copy)
            {
                var fi = new FileInfo(Organizer.Long(st.From.Path));
                if (!fi.Exists) return NoFile;
                const FileAttributes systemFile = FileAttributes.Hidden | FileAttributes.System;
                if ((fi.Attributes & systemFile) == systemFile) return "this is now a hidden system file";
                if ((fi.Attributes & (FileAttributes.Offline | (FileAttributes)Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS)) != 0)
                    return "this file is now only available in the cloud";
                if (fi.Length != st.From.Size) return "this file changed since the preview (different size)";
                if (st.From.Modified > 0 && fi.LastWriteTimeUtc.ToFileTimeUtc() != st.From.Modified)
                    return "this file changed since the preview (different modified date)";
            }
            bool sameFile = string.Equals(st.From.Path, st.To, StringComparison.OrdinalIgnoreCase);
            if (!sameFile && (File.Exists(Organizer.Long(st.To)) || Directory.Exists(Organizer.Long(st.To)))) return "the new name is now taken";
            return null;
        }

        static void Succeed(Step st, Progress p)
        {
            st.Status = StepStatus.Done;
            Interlocked.Increment(ref p.Done);
        }

        static void Fail(Step st, string why, Progress p)
        {
            st.Status = StepStatus.Failed;
            st.Note = why;
            st.Locked = Elevation.Lacks(why);
            Interlocked.Increment(ref p.Failed);
        }

        static string Line(string kind, Step st, long modified, long created, long fileId) =>
            kind + "\t" + st.From.Path + "\t" + st.To + "\t" + st.From.Size + "\t" + modified + "\t" + created + "\t" + fileId.ToString(CultureInfo.InvariantCulture);

        /// <summary>Makes the folders a path needs; returns the ones made, outermost first (undo removes them if left empty).</summary>
        static IEnumerable<string> MakeFolders(string dir)
        {
            var missing = new Stack<string>();
            for (string d = dir; !string.IsNullOrEmpty(d) && !Directory.Exists(Organizer.Long(d)); d = Path.GetDirectoryName(d)) missing.Push(d);
            while (missing.Count > 0)
            {
                string d = missing.Pop();
                string path = Organizer.Long(d);
                if (CreateDirectoryW(path, IntPtr.Zero)) yield return d;
                else
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != 183 || !Directory.Exists(path)) throw new Win32Exception(error);
                }
            }
        }

        internal static string Message(int err) => new Win32Exception(err).Message.TrimEnd('.');

        /// <summary>
        /// Puts the files of a run back, the last first.  A file is only moved back when it is still where the run put
        /// it, still the same size, and nothing has taken its old place.  A file copied to another drive is copied back
        /// and compared the same way.  Folders the run made are removed if they are empty.
        /// </summary>
        public static int Undo(string file, Progress progress, CancellationToken ct, out List<string> problems) => Undo(file, progress, ct, out problems, null);

        /// <param name="part">What of the run goes back now; null: all of it.</param>
        static int Undo(string file, Progress progress, CancellationToken ct, out List<string> problems, WayBack.Part part)
        {
            if (ct.IsCancellationRequested) { problems = new List<string>(); return 0; }
            if (file.EndsWith(".undone", StringComparison.OrdinalIgnoreCase)) { problems = new List<string>(); return 0; }
            using var journal = OpenRecord(file);
            var lines = new List<string>();
            using (var reader = new StreamReader(journal, Encoding.UTF8, true, 4096, leaveOpen: true))
                for (string line; (line = reader.ReadLine()) != null;) lines.Add(UndoLog.Read(line));
            var restored = new byte[lines.Count];   // 1: a prior undo, 2: restored this time, 3: stays for now
            for (int i = 1; i < lines.Count; i++)
            {
                if (lines[i] == "retained" && lines[i - 1].StartsWith("copy\t", StringComparison.Ordinal))
                    lines[i - 1] = "kept" + lines[i - 1].Substring(4);
                else if (lines[i].StartsWith("undid\t", StringComparison.Ordinal) &&
                         ReadNumber(lines[i], 6, lines[i].Length, out long at) && at > 0 && at < i &&
                         IsUndoRecord(lines[(int)at]))
                    restored[(int)at] = 1;
                else if (ReadNow(lines[i], i, out int which, out string there)) lines[which] = there;
            }
            part?.Choose(lines, restored);
            var since = new PutBackSince(file, () => PlacesOf(lines, restored));   // (asked for now: of the lines that go back)
            var notes = new UndoNotes(journal, since);
            var folders = new List<string>();
            var made = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // folders that were gone and had to be made again
            var all = new List<string>();
            int back = 0;
            // Undo moves and folder renames backwards. Only independent file renames can run together.
            var byFolder = RenamedByFolder(lines, restored);
            void UndoGroup(string dir, List<int> indexes, int first, int end)
            {
                var found = new List<string>();
                int put = UndoLines(lines, indexes, first, end, restored, progress, ct, found, folders, made, notes, since, dir);
                lock (all)
                {
                    all.AddRange(found);
                    back += put;
                }
            }
            void UndoRanges(string dir, List<int> indexes)
            {
                Rename.RenameRun.RunRanges(dir, indexes.Count, ct, (block, at) => RenameItem(block, lines[indexes[at]], dir),
                    (first, end) => UndoGroup(dir, indexes, first, end));
            }
            if (byFolder != null && byFolder.Count > 1)
            {
                int count = byFolder.Values.Sum(group => group.Count);
                int workers = RenameWorkers(byFolder.Keys, byFolder.Count, count, ct);
                int split = Rename.RenameRun.SplitAt(count, byFolder.Count, workers);
                Parallel.ForEach(byFolder, new ParallelOptions { MaxDegreeOfParallelism = workers }, mine =>
                {
                    if (mine.Value.Count < split) UndoGroup(mine.Key, mine.Value, 0, mine.Value.Count);
                    else UndoRanges(mine.Key, mine.Value);
                });
            }
            else if (byFolder != null && byFolder.Count == 1)
            {
                var only = byFolder.First();
                UndoRanges(only.Key, only.Value);
            }
            else back = UndoLines(lines, null, 0, lines.Count, restored, progress, ct, all, folders, made, notes, since);
            problems = all;
            bool rest = Array.IndexOf(restored, (byte)3) >= 0;
            var wanted = part?.Folders.Count > 0 ? new HashSet<string>(part.Folders.Select(line => lines[line])) : null;
            if (rest && !part.Own) KeepTouched(folders, lines, restored, wanted);
            // Folder records are in reverse order, so children are handled before their parents.
            foreach (var record in folders)
                try { RemoveCreatedFolder(record, made, since, wanted?.Contains(record) == true); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // (it stays)
            if (made.Count > 0) foreach (var record in folders) DressFolder(record, made);
            var putBack = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < restored.Length; i++)
            {
                if (restored[i] != 2) continue;
                part?.Back.Add(i);
                var fields = lines[i].Split(JournalSeparator, 4);
                if (fields.Length < 3) continue;
                if (fields[0] == "move" || fields[0] == "transfer") putBack[fields[2]] = fields[1];
                else if (fields[0] == "copy" || fields[0] == "kept") putBack[fields[2]] = null;
            }
            progress.PutBack = putBack;
            if (putBack.Count > 0) Undone?.Invoke(file, putBack);
            bool complete = problems.Count == 0 && !rest && !ct.IsCancellationRequested;
            if (complete)
                try { notes.Finish(restored, lines, part, made, complete: true); }
                catch (IOException) { }   // (no room for it: a run before this one is then only undone where nothing changed)
            if (complete && MoveFileExW(Organizer.Long(file), Organizer.Long(Path.ChangeExtension(file, ".undone")), 0))
            {
                journal.Dispose();
                TrimHistory();
                return back;
            }
            // Record completed rows before releasing the journal so a retry only touches the work left.
            if (back > 0 || made.Count > 0 || Array.IndexOf(restored, (byte)2) >= 0)
            {
                notes.Finish(restored, lines, part, made, complete: false);
                journal.Flush(true);
            }
            journal.Dispose();
            if (complete)
            {
                try { System.IO.File.Move(file, Path.ChangeExtension(file, ".undone")); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { problems.Add("The history record could not be marked as undone. " + ex.Message); }
            }
            TrimHistory();
            return back;
        }

        // More independent directories keep an NVMe drive busy during the identity checks and renames.
        // With only a few folders extra workers contend for the same metadata.
        // Count only work left on a retry. Keep small batches, shares and mixed drive letters at the usual limit.
        internal static int RenameWorkers(IEnumerable<string> folders, int folderCount, int count, CancellationToken ct)
        {
            int cpu = Environment.ProcessorCount, usual = Math.Min(4, cpu);
            if (cpu <= usual || folderCount < 32 || count < 1024 || count / folderCount < 8) return usual;
            int workers = count >= 4096 ? 16 : 12;
            return LocalNvme(folders, ct) ? Math.Min(workers, cpu) : usual;
        }

        internal static bool LocalNvme(IEnumerable<string> folders, CancellationToken ct)
        {
            string first = folders.First();
            if (first.Length < 3) return false;
            string root = first.Substring(0, 3);
            if (!VolumeInfo.IsLetterRoot(root) || Native.GetDriveTypeW(root) != 3) return false;
            var drive = VolumeInfo.Query(root);
            if (!drive.IsNtfs || drive.SeekPenalty != false || drive.BusType != "NVMe") return false;

            // A drive mounted under a folder can have different storage behind the same letter.
            var volume = new StringBuilder(260);
            foreach (string folder in folders)
                if (ct.IsCancellationRequested || !folder.StartsWith(root, StringComparison.OrdinalIgnoreCase) ||
                    !Native.GetVolumePathNameW(folder, volume, volume.Capacity) ||
                    !string.Equals(volume.ToString(), root, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        /// <summary>The lines of a log folder by folder, each folder's the last first - when every line is a file
        /// renamed within its folder; null when the log holds anything else (a move, a copy, a folder made).</summary>
        static Dictionary<string, List<int>> RenamedByFolder(List<string> lines, byte[] restored)
        {
            var groups = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            (string Folder, List<int> Rows)[] recent = null;
            string last = null;
            List<int> group = null;
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                string line = lines[i];
                if (restored[i] != 0 || line.Length == 0 || line[0] == '#' || line.StartsWith("undid\t", StringComparison.Ordinal)) continue;
                const int From = 5;    // after "move\t"
                if (!line.StartsWith("move\t", StringComparison.Ordinal) ||
                    line.IndexOf(Rename.RenameRun.DirectoryMarker, StringComparison.Ordinal) >= 0) return null;
                int fromEnd = line.IndexOf('\t', From);
                if (fromEnd <= From) return null;
                int to = fromEnd + 1, toEnd = line.IndexOf('\t', to);
                if (toEnd <= to) return null;
                int fromSlash = line.LastIndexOf('\\', fromEnd - 1, fromEnd - From);
                int toSlash = line.LastIndexOf('\\', toEnd - 1, toEnd - to);
                int length = toSlash - to;
                if (length <= 0 || fromSlash - From != length ||
                    string.Compare(line, From, line, to, length, StringComparison.OrdinalIgnoreCase) != 0) return null;
                if (length == 2 && line[to + 1] == ':') length++;
                if (last == null || last.Length != length || string.Compare(line, to, last, 0, length, StringComparison.OrdinalIgnoreCase) != 0)
                {
                    // Parallel writers interleave folders. Only cache a parent once it actually
                    // recurs. A slot is a hint: compare the whole parent before reusing its rows.
                    int slot = (length + line[to + length - 1] + 31 * line[to + Math.Max(0, length - 2)]) & 63;
                    var hit = recent == null ? default : recent[slot];
                    if (hit.Folder != null && hit.Folder.Length == length &&
                        string.Compare(line, to, hit.Folder, 0, length, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        last = hit.Folder;
                        group = hit.Rows;
                    }
                    else
                    {
                        last = line.Substring(to, length);
                        if (!groups.TryGetValue(last, out group)) groups[last] = group = new List<int>();
                        else if (lines.Count >= 256)
                        {
                            recent ??= new (string, List<int>)[64];
                            recent[slot] = (last, group);
                        }
                    }
                }
                group.Add(i);
            }
            return groups;
        }

        // RenamedByFolder already checked both parent paths. Require exactly the current file
        // record for parallel work. UndoLines still parses and checks every field before any move.
        static bool RenameItem(Rename.RenameRun.RangeCheck block, string line, string folder)
        {
            int fromEnd = line.IndexOf('\t', 5), to = fromEnd + 1, toEnd = line.IndexOf('\t', to);
            int id = toEnd;
            for (int i = 0; i < 3; i++)
            {
                id = line.IndexOf('\t', id + 1);
                if (id < 0) return false;
            }
            if (line.IndexOf('\t', id + 1) >= 0 || !ReadNumber(line, id + 1, line.Length, out long fileId)) return false;
            int prefix = folder.Length + (folder[folder.Length - 1] == '\\' ? 0 : 1);
            return block.AddId(fileId) && block.AddName(line, 5 + prefix, fromEnd) && block.AddName(line, to + prefix, toEnd);
        }

        // Up to 18 decimal digits always fit. Keep the full parser for signed
        // file IDs, longer values and old formats.
        internal static bool ReadNumber(string text, int start, int end, out long value)
        {
            if (end > start && end - start <= 18)
            {
                value = 0;
                int pos = start;
                for (; pos < end; pos++)
                {
                    int digit = text[pos] - '0';
                    if ((uint)digit > 9) break;
                    value = value * 10 + digit;
                }
                if (pos == end) return true;
            }
            return ReadNumber(text.Substring(start, end - start), out value);
        }

        // A file's number can be negative here. Neither its sign nor anything else in a record follows the region.
        static bool ReadNumber(string text, out long value) => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

        static readonly char[] JournalSeparator = { '\t' };

        // A grouped rename has seven fields. Reuse the slots and avoid a split scratch array
        // the length of the entire line. Older or extended records still use the general reader.
        static string[] MoveFields(string line, string[] fields, long[] identity)
        {
            int start = 5;
            for (int i = 1; i < fields.Length; i++)
            {
                int end = line.IndexOf('\t', start);
                bool last = i == fields.Length - 1;
                if (last != (end == -1)) return line.Split(JournalSeparator);
                if (last) end = line.Length;
                if (i <= 2) fields[i] = line.Substring(start, end - start);
                else if (!ReadNumber(line, start, end, out identity[i - 3]) || !last && identity[i - 3] < 0)
                    return line.Split(JournalSeparator);   // the general reader reports the precise error
                start = end + 1;
            }
            return fields;
        }

        // A previous restore can have moved the item before recording its success.
        // Reconcile only a move that preserved its identity. A copied-back file
        // has a new ID, so neither matching data nor a familiar name proves it.
        static bool AlreadyBack(string original, string destination, long size, long modified, long created, long fileId,
            bool directory, byte[] restored, int index, Progress progress)
        {
            if (fileId == 0 || created <= 0 || (!directory && modified <= 0) ||
                string.Equals(original, destination, StringComparison.OrdinalIgnoreCase)) return false;
            using var handle = Native.CreateFileW(Organizer.Long(original), Native.FILE_READ_ATTRIBUTES,
                Native.FILE_SHARE_READ, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OPEN_REPARSE_POINT |
                (directory ? Native.FILE_FLAG_BACKUP_SEMANTICS : 0), IntPtr.Zero);
            if (handle.IsInvalid || !Organizer.GetFileInformationByHandle(handle, out var info) ||
                (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 ||
                directory != ((info.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) ||
                fileId != (((long)info.IndexHigh << 32) | info.IndexLow) || created != info.CreationTime ||
                !directory && (size != (((long)info.SizeHigh << 32) | info.SizeLow) || modified != info.LastWriteTime))
                return false;

            // Access denied or a sharing violation cannot establish that a path is free.
            if (GetFileAttributesW(Organizer.Long(destination)) != uint.MaxValue) return false;
            int error = Marshal.GetLastWin32Error();
            if (error != 2 && error != 3) return false;
            restored[index] = 2;
            Interlocked.Increment(ref progress.AlreadyBack);
            Interlocked.Increment(ref progress.Done);
            return true;
        }

        /// <summary>Puts back what these lines of a log say was done, in the order given; returns how many files.</summary>
        static int UndoLines(List<string> lines, List<int> indexes, int first, int end, byte[] restored,
            Progress progress, CancellationToken ct, List<string> problems, List<string> folders, HashSet<string> made,
            UndoNotes notes, PutBackSince since, string sameFolder = null)
        {
            int back = 0;
            using var folder = new Rename.RenameRun.OpenFolder();   // the folder being renamed in (see below), kept open from line to line
            using var staging = new CopyStaging();
            using var places = new UndoPlaces();
            HashSet<string> blockedFolders = null;
            var fields = sameFolder == null ? null : new[] { "move", null, null, null, null, null, null };
            var identity = fields == null ? null : new long[4];
            // Groups already contain journal indexes in reverse order. Share the immutable list
            // across workers. A mixed journal walks backwards directly, including folder records.
            for (int pos = first; pos < end; pos++)
            {
                WorkPause.Point(ct);
                if (ct.IsCancellationRequested) break;
                int index = indexes == null ? lines.Count - 1 - pos : indexes[pos];
                if (restored[index] != 0) continue;
                string line = lines[index];
                if (line.Length == 0 || line[0] == '#') continue;
                if (line.IndexOf('\0') >= 0)
                {
                    problems.Add("The undo record at line " + (index + 1) + " could not be read.");
                    continue;
                }
                var parts = fields == null ? line.Split(JournalSeparator) : MoveFields(line, fields, identity);
                if (parts[0] == "undid" || parts[0] == "retained") continue;
                if (parts[0] == "transfer")
                {
                    try
                    {
                        string problem = UndoTransfer(parts, progress, staging, places, made, notes, since, restored, index, ct, out string retained);
                        if (restored[index] == 2) continue;   // (it was there already)
                        if (problem == null) { back++; restored[index] = 2; }
                        else problems.Add(problem);
                        if (retained != null) problems.Add(retained);
                    }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex) { problems.Add(ex.Message); }
                    Interlocked.Increment(ref progress.Done);
                    continue;
                }
                if (parts[0] == "folder" && parts.Length >= 2) { folders.Add(line); continue; }
                if (parts.Length < 4 || !(parts[0] == "move" || parts[0] == "copy" || parts[0] == "kept"))
                {
                    problems.Add("The undo record at line " + (index + 1) + " could not be read.");
                    continue;
                }
                string from = parts[1], to = parts[2];
                bool directory = parts[0] == "move" && parts.Length > 7 && parts[7] == "directory";
                if (blockedFolders != null && blockedFolders.Any(path => Safety.Holds(path, to)))
                {
                    problems.Add(to + ": its original folder must be restored first");
                    continue;
                }
                bool parsed = ReferenceEquals(parts, fields);
                long size = parsed ? identity[0] : 0;
                if (!parsed && (!ReadNumber(parts[3], out size) || size < 0))
                {
                    problems.Add(to + ": the undo record has an invalid file size");
                    continue;
                }
                long modified = 0, created = 0, fileId = 0;
                if (parsed)
                {
                    modified = identity[1];
                    created = identity[2];
                    fileId = identity[3];
                }
                else if (parts.Length > 4 && (!ReadNumber(parts[4], out modified) || modified < 0) ||
                    parts.Length > 5 && (!ReadNumber(parts[5], out created) || created < 0) ||
                    parts.Length > 6 && !ReadNumber(parts[6], out fileId))
                {
                    problems.Add(to + ": the Undo record does not clearly identify this file");
                    continue;
                }
                if (fileId == 0 && (created == 0 || !directory && modified == 0))
                {
                    problems.Add(to + ": Undo cannot tell for certain which item belongs here");
                    continue;
                }
                progress.Current = to;
                // A file renamed within its folder (every line of a Rename page run) gets its name back the way it was
                // given: through the open folder, where one call opens the file by name, compares its size, and
                // renames it without replacing anything - the checks below, with nothing able to change in between.
                string dir = sameFolder;
                if (parts[0] == "move" && dir == null)
                {
                    string candidate = Path.GetDirectoryName(to);
                    if (string.Equals(candidate, Path.GetDirectoryName(from), StringComparison.OrdinalIgnoreCase)) dir = candidate;
                }
                if (directory && dir == null)
                {
                    problems.Add(to + ": a folder rename must stay in its original location");
                    continue;
                }
                if (dir != null)
                {
                    int why = 0;
                    var outcome = directory ? Rename.RenameRun.Outcome.NotThisWay :
                        folder.Rename(dir, Path.GetFileName(to), Path.GetFileName(from), size, modified, created, fileId, out why);
                    if (outcome == Rename.RenameRun.Outcome.NotThisWay)
                        outcome = Rename.RenameRun.Plain(to, from, size, modified, created, fileId, out why, directory);
                    // Undo of a later run brought it back from another drive: it is the same item with another number.
                    long now = 0;
                    bool other = outcome == Rename.RenameRun.Outcome.Changed && created > 0 && since.IsBack(to, directory, size, modified, created, out now) && now != fileId;
                    // (a folder made again has a date of its own: there its number tells)
                    if (other) outcome = Rename.RenameRun.Plain(to, from, size, modified, directory && now != 0 ? 0 : created, fileId = now, out why, directory);
                    if (outcome == Rename.RenameRun.Outcome.Done)
                    {
                        back++;
                        restored[index] = 2;
                        if (other) notes.Had(index, line, fileId);
                        else if (directory) since.Now(line);
                        Interlocked.Increment(ref progress.Done);
                        continue;
                    }
                    if (outcome == Rename.RenameRun.Outcome.Gone &&
                        AlreadyBack(from, to, size, modified, created, fileId, directory, restored, index, progress)) continue;
                    problems.Add(outcome == Rename.RenameRun.Outcome.Gone ? to + ": " + NoLonger(directory)
                                   : outcome == Rename.RenameRun.Outcome.Changed ? to + ": " + ChangedSince(directory)
                                   : outcome == Rename.RenameRun.Outcome.Taken ? from + ": its old name is now taken"
                                   : to + ": " + Rename.RenameRun.Why(outcome, why, directory));
                    if (directory) (blockedFolders ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(from);
                    continue;
                }
                var there = new FileInfo(Organizer.Long(to));
                if (!there.Exists)
                {
                    if (parts[0] != "move" || !AlreadyBack(from, to, size, modified, created, fileId, false, restored, index, progress))
                        problems.Add(to + ": " + NoFile);
                    continue;
                }
                if (there.Length != size || modified > 0 && there.LastWriteTimeUtc.ToFileTimeUtc() != modified ||
                    created > 0 && there.CreationTimeUtc.ToFileTimeUtc() != created)
                {
                    problems.Add(to + ": " + ChangedSince(false));
                    continue;
                }
                // A failed lookup returns zero. Keep the recorded identity unless a later undo explains the change.
                long putBackId = 0;
                bool numbered = fileId != 0 && created > 0 && IdOf(to) != fileId && since.IsBack(to, false, size, modified, created, out putBackId);
                if (numbered) fileId = putBackId;
                if (parts[0] == "kept")
                {
                    // the original never left: the copy goes, if it is still the same
                    try
                    {
                        using var keep = new FileStream(Organizer.Long(from), FileMode.Open, FileAccess.Read, FileShare.Read);
                        string copyName = Organizer.Long(to);
                        using var copy = Native.CreateFileW(copyName, DeleteAccess | Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ,
                            IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
                        if (copy.IsInvalid || !Organizer.GetFileInformationByHandle(copy, out var info))
                            problems.Add(to + ": the copy could not be protected from changes during the undo");
                        else if ((fileId != 0 && fileId != (((long)info.IndexHigh << 32) | info.IndexLow)) ||
                                 size != (((long)info.SizeHigh << 32) | info.SizeLow) ||
                                 modified > 0 && info.LastWriteTime != modified || created > 0 && info.CreationTime != created ||
                                 (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 ||
                                 // (a copy on a FAT drive lacks the download mark it was made without)
                                 !SameContents(Organizer.Long(from), copyName, ct, false, true, out _) || !SameContents(copyName, Organizer.Long(from), ct, streamsOnly: true))
                            problems.Add(to + ": the copy and the original no longer match, so both were kept");
                        else if (ScannedDelete.Unlink(copy, (FileAttributes)info.Attributes, out string error))
                        {
                            back++;
                            restored[index] = 2;
                            Interlocked.Increment(ref progress.Done);
                        }
                        else problems.Add(to + ": " + error);
                    }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex) { problems.Add(to + ": " + ex.Message); }
                    continue;
                }
                bool sameFile = string.Equals(from, to, StringComparison.OrdinalIgnoreCase);
                if (!sameFile && (System.IO.File.Exists(Organizer.Long(from)) || Directory.Exists(Organizer.Long(from)))) { problems.Add(from + ": its old name is now taken"); continue; }
                try
                {
                    foreach (var _ in MakeFolders(Path.GetDirectoryName(from))) { }
                    if (parts[0] == "move")
                    {
                        var outcome = Rename.RenameRun.Plain(to, from, size, modified, created, fileId, out int err);
                        if (outcome == Rename.RenameRun.Outcome.Done)
                        {
                            back++;
                            restored[index] = 2;
                            if (numbered) notes.Had(index, line, fileId);
                            Interlocked.Increment(ref progress.Done);
                            continue;
                        }
                        if (err != ERROR_NOT_SAME_DEVICE)
                        {
                            problems.Add(to + ": " + Rename.RenameRun.Why(outcome, err));
                            continue;
                        }
                    }
                    var step = new Step { From = new Source { Path = to, Size = size, FileId = fileId, Created = created, Modified = modified }, To = from, CrossDrive = true };
                    string kept = CopyBack(step, progress, staging, notes, index, line, ct, out string error);
                    if (error != null) problems.Add(to + ": " + error);
                    else
                    {
                        // The verified file is back under its original name. Report the extra copy,
                        // but never try to put another file over this one on the next retry.
                        if (kept != null) problems.Add(to + ": " + kept);
                        back++;
                        restored[index] = 2;
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { problems.Add(to + ": " + ex.Message); }
                Interlocked.Increment(ref progress.Done);
            }
            return back;
        }

        // ------------------------------------------------------------------ Windows

        const int ERROR_NOT_SAME_DEVICE = 17;
        const uint DeleteAccess = 0x00010000;
        const uint COPY_FILE_FAIL_IF_EXISTS = 1;
        const uint PROGRESS_CONTINUE = 0, PROGRESS_CANCEL = 1;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool CreateDirectoryW(string path, IntPtr security);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool RemoveDirectoryW(string path);


        delegate uint CopyProgressRoutine(long totalFileSize, long totalBytesTransferred, long streamSize, long streamBytesTransferred,
            uint streamNumber, uint callbackReason, IntPtr sourceFile, IntPtr destinationFile, IntPtr data);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern bool MoveFileExW(string existing, string newName, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CopyFileExW(string existing, string newName, CopyProgressRoutine progress, IntPtr data, ref int cancel, uint flags);
    }
}
