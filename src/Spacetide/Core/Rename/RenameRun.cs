using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core.Organize;

namespace Spacetide.Core.Rename
{
    /// <summary>
    /// Carries a <see cref="RenamePlan"/> out, as fast as Windows renames.
    /// <list type="bullet">
    /// <item>Each folder is opened once; its files are then opened by their names alone, relative to it, and renamed
    /// in place - no path is walked down from the drive for every file.</item>
    /// <item>What was checked with separate questions before - still there? the same size? the new name still free? -
    /// is answered by the rename itself: opening the file fails when it is gone, its size is read from the open
    /// file, and Windows refuses a name that is taken (nothing is ever replaced).  Nothing can change between the
    /// check and the rename.</item>
    /// <item>Independent folders can run together. In one large folder on local NVMe, independent files can too.</item>
    /// <item>Every file renamed is written to the run's log right away, in the format of
    /// <see cref="OrganizeRun"/>, whose Undo puts the names back.</item>
    /// </list>
    /// </summary>
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    public static unsafe class RenameRun
    {
        internal const string DirectoryMarker = "\tdirectory";
        public enum Outcome { Done, Gone, Changed, Taken, InUse, Refused, NotThisWay }

        /// <summary>Tests: every rename the plain way (MoveFileEx), as on a file system that does not rename through a folder.</summary>
        internal static bool PlainOnlyForTests = false;
#if TESTS
        /// <summary>Tests: told after each name how many are done, to stop a run at one.</summary>
        internal static Action<int> DoneForTests;
#endif

        /// <summary>What a run of the plan has not renamed, in its order: what it did not come to and, if asked for, what was refused.</summary>
        internal static int[][] Left(RenamePlan plan, bool refused)
        {
            var left = new int[plan.Order.Length][];
            for (int f = 0; f < left.Length; f++)
            {
                if (plan.Order[f] == null) continue;
                var names = Array.FindAll(plan.Order[f], i => RenamePlan.WillRename(plan.State[i]) || refused && plan.State[i] == FileState.Failed);
                if (names.Length > 0) left[f] = names;
            }
            return left;
        }

        /// <summary>Takes up names that were refused once more: another <see cref="Apply"/> of the plan does these and what it had not come to.</summary>
        internal static void Again(RenamePlan plan, int[][] names)
        {
            foreach (var folder in names)
                foreach (int i in folder ?? Array.Empty<int>())
                {
                    if (plan.State[i] != FileState.Failed) continue;
                    plan.State[i] = FileState.Ready;
                    plan.Note[i] = null;
                }
        }

        /// <summary>Renames the files of the plan; returns the log written (null when nothing was renamed).  Each
        /// file's state becomes Renamed or Failed (with the reason in its note).</summary>
        /// <param name="protect">Why a folder keeps its name, also a program's; asked where a folder really is, when it is listed through a link.</param>
        public static string Apply(RenamePlan plan, string title, OrganizeRun.Progress progress, CancellationToken ct, Func<string, string> protect = null)
        {
            if (!plan.CanApply || ct.IsCancellationRequested) return null;
            var list = plan.List;
            if (plan.Edits != list.Edits) throw new InvalidOperationException("The list changed after these names were worked out.");
            var folders = new List<int>();
            for (int f = 0; f < plan.Order.Length; f++)
                if (plan.Order[f] != null) folders.Add(f);
            if (folders.Count == 0) return null;
            using (var log = new UndoLog(title, UndoLog.Renames))
            {
                bool ended = false;   // the record cannot be written any more: no other name is changed
                void InRange(int f, int first, int end)
                {
                    var folder = list.Folders[f];
                    using var open = new OpenFolder();
                    byte[] buffer = null;
                    string real = null;   // where the folder is without links, once it is asked for
                    string Kept(string name, string newName)
                    {
                        real ??= Safety.RealPath(folder.Path) ?? folder.Path;
                        if (protect == null || string.Equals(real, folder.Path, StringComparison.OrdinalIgnoreCase)) return null;
                        return protect(Copy.CopyPlan.Join(real, name)) ?? protect(Copy.CopyPlan.Join(real, newName));
                    }
                    for (int at = first; at < end; at++)
                    {
                        int i = plan.Order[f][at];
                        WorkPause.Point(ct);   // between files
                        if (ct.IsCancellationRequested || Volatile.Read(ref ended)) return;
                        if (!RenamePlan.WillRename(plan.State[i])) continue;
                        string from = folder.PathOf(list.Name[i]), to = folder.PathOf(plan.NewName[i]);
                        progress.Current = from;
                        bool directory = list.IsDirectory(i);
                        var rules = IgnoredPaths.Current;
                        if (((rules.Active ? rules.Block(from, directory) ?? rules.Block(to, directory) : null) ??
                            (directory ? Kept(list.Name[i], plan.NewName[i]) : null)) is string reason)
                        {
                            plan.State[i] = FileState.Failed;
                            plan.Note[i] = reason;
                            Interlocked.Increment(ref progress.Failed);
                            continue;
                        }
                        long size = directory ? 0 : list.Size[i];
                        long modified = list.Modified[i], created = list.Created[i], fileId = list.FileId[i];
                        int error = 0;
                        var outcome = directory ? Outcome.NotThisWay :
                            open.Rename(folder.Path, list.Name[i], plan.NewName[i], size, modified, created, fileId, out error);
                        if (outcome == Outcome.NotThisWay) outcome = Plain(from, to, size, modified, created, fileId, out error, directory);
                        if (outcome == Outcome.Done)
                        {
                            int bytes = JournalLine(ref buffer, from, to, size, modified, created, fileId, directory);
                            try { lock (log) log.Write(buffer, bytes); }
                            catch (UndoLog.NotWritten ex)
                            {
                                Volatile.Write(ref ended, true);
                                if (Plain(to, from, size, modified, created, fileId, out _, directory) == Outcome.Done)
                                {
                                    plan.State[i] = FileState.Failed;
                                    plan.Note[i] = ex.Message;
                                    Interlocked.Increment(ref progress.Failed);
                                    return;
                                }
                                plan.Note[i] = string.Format(UndoLog.NoWayBack, ex.Message);
                            }
                            plan.State[i] = FileState.Renamed;
                            Interlocked.Increment(ref progress.Done);
#if TESTS
                            DoneForTests?.Invoke(progress.Done);
#endif
                        }
                        else
                        {
                            plan.State[i] = FileState.Failed;
                            plan.Note[i] = Why(outcome, error, directory);
                            Interlocked.Increment(ref progress.Failed);
                        }
                    }
                }
                void InOneFolder(int f) => InRange(f, 0, plan.Order[f].Length);
                var parallel = new ParallelOptions
                {
                    MaxDegreeOfParallelism = plan.DirectoriesReady == 0
                        ? OrganizeRun.RenameWorkers(folders.Select(f => list.Folders[f].Path), folders.Count, plan.Ready, ct)
                        : Math.Min(4, Environment.ProcessorCount)
                };
                int split = SplitAt(plan.Ready, folders.Count, parallel.MaxDegreeOfParallelism);
                void InFileFolder(int f)
                {
                    if (plan.Order[f].Length < split) InOneFolder(f);
                    else InRanges(f);
                }
                void InRanges(int f)
                {
                    var order = plan.Order[f];
                    RunRanges(list.Folders[f].Path, order.Length, ct, (block, at) =>
                    {
                        int i = order[at];
                        string from = list.Name[i], to = plan.NewName[i];
                        return block.AddId(list.FileId[i]) && block.AddName(from, 0, from?.Length ?? 0) &&
                            block.AddName(to, 0, to?.Length ?? 0);
                    }, (first, end) => InRange(f, first, end));
                }
                if (folders.Count == 1 && plan.DirectoriesReady == 0) InRanges(folders[0]);
                else if (folders.Count == 1) InOneFolder(folders[0]);
                else if (plan.DirectoriesReady == 0) Parallel.ForEach(folders, parallel, InFileFolder);
                else
                {
                    // Undo reads the journal backwards. Finish descendants before moving their containing directories.
                    foreach (var level in folders.GroupBy(f => list.Folders[f].Path.TrimEnd('\\').Count(c => c == '\\')).OrderByDescending(g => g.Key))
                    {
                        if (ct.IsCancellationRequested) break;
                        Parallel.ForEach(level, parallel, InOneFolder);
                    }
                }
                int left = plan.Ready - progress.Done;
                return log.Finish(stopped: left > 0 && ct.IsCancellationRequested, left);
            }
        }

        // Reuse the row buffer, including its constant prefix. The common case needs no
        // number strings. Retain the current culture's sign for negative values (e.g. file IDs).
        internal static int JournalLine(ref byte[] row, string from, string to, long size, long modified, long created, long fileId, bool directory)
        {
            var utf8 = UndoLog.Utf8;
            string signed = (size | modified | created | fileId) < 0 ? $"\t{size}\t{modified}\t{created}\t{fileId}" : null;
            int extra = directory ? DirectoryMarker.Length : 0;
            const int numbers = 4 * 20; // separator and up to 19 digits each
            // The prefix, the tab between names and CRLF take eight bytes.
            int capacity = 8 + utf8.GetMaxByteCount(from.Length + to.Length + (signed?.Length ?? 0)) + numbers + extra;
            if (row == null || row.Length < capacity)
            {
                row = new byte[Math.Max(1024, capacity)];
                utf8.GetBytes("move\t", 0, 5, row, 0);
            }
            int bytes = 5;
            bytes += utf8.GetBytes(from, 0, from.Length, row, bytes);
            row[bytes++] = (byte)'\t';
            bytes += utf8.GetBytes(to, 0, to.Length, row, bytes);
            if (signed != null) bytes += utf8.GetBytes(signed, 0, signed.Length, row, bytes);
            else
            {
                int end = bytes + numbers, at = end;
                Put(row, ref at, (ulong)fileId);
                Put(row, ref at, (ulong)created);
                Put(row, ref at, (ulong)modified);
                Put(row, ref at, (ulong)size);
                Buffer.BlockCopy(row, at, row, bytes, end - at);
                bytes += end - at;
            }
            if (directory) bytes += utf8.GetBytes(DirectoryMarker, 0, extra, row, bytes);
            row[bytes++] = (byte)'\r';
            row[bytes++] = (byte)'\n';
            return bytes;

            static void Put(byte[] line, ref int at, ulong value)
            {
                do { line[--at] = (byte)('0' + (int)(value % 10)); value /= 10; } while (value != 0);
                line[--at] = (byte)'\t';
            }
        }

        const int MinimumBlock = 256;
        const int LargeBlock = 1024;
        static int RangeWorkers(int count) => count >= LargeBlock ? 8 : 4;

        // At most one folder can hold a majority. Its existing worker takes one
        // range. Leave enough processors for all other active folders.
        internal static int SplitAt(int count, int folders, int workers) =>
            Environment.ProcessorCount >= Math.Min(folders, workers) + RangeWorkers(count) - 1
                ? Math.Max(MinimumBlock, count / 2 + 1) : int.MaxValue;

        // Finish each block before inspecting the next. This bounds memory and preserves dependencies
        // across blocks. Within a block even one shared name or file identity keeps the original order.
        internal static void RunRanges(string folder, int count, CancellationToken ct,
            Func<RangeCheck, int, bool> entry, Action<int, int> run)
        {
            const int Block = 2048;
            // For a long run in one directory, extra workers wait on the same
            // directory index. Two still overlap the file checks during Rename and Undo.
            int workers = Math.Min(count >= 8 * Block ? 2 : RangeWorkers(count), Environment.ProcessorCount);
            if (count < MinimumBlock || workers < 2 || !OrganizeRun.LocalNvme(new[] { folder }, ct))
            {
                run(0, count);
                return;
            }

            var check = new RangeCheck(Math.Min(count, Block));
            for (int first = 0; first < count && !ct.IsCancellationRequested;)
            {
                int length = Math.Min(Block, count - first);
                if (first > 0) check.Clear();
                bool independent = length >= MinimumBlock;
                for (int i = first; independent && i < first + length; i++)
                    independent = entry(check, i);
                if (independent)
                    Parallel.For(0, workers, w => run(first + length * w / workers, first + length * (w + 1) / workers));
                else run(first, first + length);
                first += length;
            }
        }

        // These tables can only reject parallel work. A repeated key (even a
        // hash collision) sends the whole block through the ordered path.
        internal sealed class RangeCheck
        {
            readonly ulong[] _names, _ids;

            public RangeCheck(int capacity)
            {
                _names = new ulong[capacity * 4];
                _ids = new ulong[capacity * 2];
            }

            public void Clear()
            {
                Array.Clear(_names, 0, _names.Length);
                Array.Clear(_ids, 0, _ids.Length);
            }

            public bool AddId(long id) => Add(_ids, unchecked((ulong)id));

            // Work directly on journal fields. Reject short-name aliases,
            // path components and differences between volume case tables.
            public bool AddName(string text, int start, int end)
            {
                if (end <= start || text[end - 1] == '.' || text[end - 1] == ' ') return false;
                ulong hash = 14695981039346656037UL;
                for (int i = start; i < end; i++)
                {
                    char c = text[i];
                    if (c < ' ' || c >= 127 || c == '~' || c == ':' || c == '\\' || c == '/') return false;
                    hash = unchecked((hash ^ NameComparer.Fold(c)) * 1099511628211UL);
                }
                return Add(_names, hash);
            }

            static bool Add(ulong[] table, ulong key)
            {
                if (key == 0) return false;
                // Nearby NTFS file IDs can share many low bits. Spread the
                // full key by multiplication before selecting a slot.
                uint hash = (uint)(unchecked(key * 11400714819323198485UL) >> 32);
                int at = (int)(((ulong)hash * (uint)table.Length) >> 32);
                // Fall back to ordered work for pathological clusters too.
                for (int n = 0; n < 64; n++)
                {
                    if (table[at] == 0)
                    {
                        table[at] = key;
                        return true;
                    }
                    if (table[at] == key) return false;
                    if (++at == table.Length) at = 0;
                }
                return false;
            }
        }

        /// <summary>Why a file was not renamed, in the words the preview uses.</summary>
        public static string Why(Outcome outcome, int win32Error, bool folder = false)
        {
            switch (outcome)
            {
                case Outcome.Gone: return OrganizeRun.NoLonger(folder);
                case Outcome.Changed: return "this item was changed or replaced since the preview";
                case Outcome.Taken: return "the new name is now taken";
                case Outcome.InUse: return "another program has it open";
                default: return OrganizeRun.Message(win32Error);
            }
        }

        /// <summary>
        /// Keeps the current folder open. Only mixed undo logs need the other seven slots.
        /// </summary>
        internal sealed class OpenFolder : IDisposable
        {
            bool _tryStat = OsVersion.Build >= 22000;
            string _path;
            IntPtr _handle;
            (string Path, IntPtr Handle)[] _others;
            int _next;

            void Select(string folder)
            {
                if (string.Equals(_path, folder, StringComparison.OrdinalIgnoreCase)) return;
                if (_path != null)
                {
                    _others ??= new (string, IntPtr)[7];
                    for (int i = 0; i < _others.Length; i++)
                    {
                        var slot = _others[i];
                        if (!string.Equals(slot.Path, folder, StringComparison.OrdinalIgnoreCase)) continue;
                        _others[i] = (_path, _handle);
                        _path = slot.Path;
                        _handle = slot.Handle;
                        return;
                    }
                    if (_others[_next].Handle != IntPtr.Zero) Native.NtClose(_others[_next].Handle);
                    _others[_next] = (_path, _handle);
                    _next = (_next + 1) % _others.Length;
                }
                _path = folder;
                _handle = IntPtr.Zero;
                if (!PlainOnlyForTests) _handle = FolderListing.Open(folder);
            }

            public Outcome Rename(string folder, string name, string newName, long size, long modified, long created, long fileId, out int win32Error)
            {
                win32Error = 0;
                Select(folder);
                if (_handle == IntPtr.Zero) return Outcome.NotThisWay;
                var outcome = InFolder(_handle, name, newName, size, modified, created, fileId, ref _tryStat, out win32Error);
                if (outcome == Outcome.NotThisWay)
                {
                    Native.NtClose(_handle);
                    _handle = IntPtr.Zero;
                }
                return outcome;
            }

            public void Dispose()
            {
                if (_handle != IntPtr.Zero) Native.NtClose(_handle);
                if (_others != null)
                    foreach (var slot in _others)
                        if (slot.Handle != IntPtr.Zero) Native.NtClose(slot.Handle);
                _others = null;
                _path = null;
                _handle = IntPtr.Zero;
                _next = 0;
            }
        }

        // ------------------------------------------------------------------ one file

        const uint DELETE = 0x00010000, FILE_NON_DIRECTORY_FILE = 0x40, FILE_WRITE_ATTRIBUTES = 0x100;
        const int FileNetworkOpenInformation = 34, FileRenameInformation = 10, FileBasicInformation = 4, FileBasicInfo = 0;
        const int STATUS_ACCESS_DENIED = unchecked((int)0xC0000022);
        const int STATUS_OBJECT_NAME_NOT_FOUND = unchecked((int)0xC0000034), STATUS_OBJECT_PATH_NOT_FOUND = unchecked((int)0xC000003A),
                  STATUS_OBJECT_NAME_COLLISION = unchecked((int)0xC0000035), STATUS_SHARING_VIOLATION = unchecked((int)0xC0000043),
                  STATUS_DELETE_PENDING = unchecked((int)0xC0000056), STATUS_FILE_IS_A_DIRECTORY = unchecked((int)0xC00000BA),
                  STATUS_INVALID_DEVICE_REQUEST = unchecked((int)0xC0000010), STATUS_NOT_IMPLEMENTED = unchecked((int)0xC0000002),
                  STATUS_NOT_SAME_DEVICE = unchecked((int)0xC00000D4);

        [DllImport("ntdll.dll")]
        static extern int NtSetInformationFile(IntPtr file, out Native.IO_STATUS_BLOCK io, void* info, uint length, int infoClass);

        [DllImport("ntdll.dll")]
        static extern int RtlNtStatusToDosError(int status);

        /// <summary>
        /// One file of an open folder gets a new name in that folder: opened by its name, its size compared with
        /// <paramref name="size"/> (below 0: any), renamed without replacing anything, closed.
        /// <see cref="Outcome.NotThisWay"/> when this file system does not rename like that (then: <see cref="Plain"/>).
        /// </summary>
        static Outcome InFolder(IntPtr folder, string name, string newName, long size, long modified, long created, long fileId, ref bool tryStat, out int win32Error)
        {
            win32Error = 0;
            IntPtr h = IntPtr.Zero;
            int status = 0;
            // opened to set its times as well, to keep its creation time (KeepCreated); where that is not allowed, to
            // rename it alone
            bool keep = true;
            while (true)
            {
                uint access = DELETE | Native.SYNCHRONIZE | Native.FILE_READ_ATTRIBUTES | (keep ? FILE_WRITE_ATTRIBUTES : 0);
                fixed (char* p = name)
                {
                    var us = new Native.UNICODE_STRING { Length = (ushort)(name.Length * 2), MaximumLength = (ushort)(name.Length * 2), Buffer = (IntPtr)p };
                    var oa = new Native.OBJECT_ATTRIBUTES { Length = sizeof(Native.OBJECT_ATTRIBUTES), RootDirectory = folder, ObjectName = (IntPtr)(&us), Attributes = Native.OBJ_CASE_INSENSITIVE };
                    // a link is renamed itself (not what it points to), a cloud-only file is not downloaded
                    status = Native.NtOpenFile(out h, access, ref oa, out _, Native.FILE_SHARE_READ,
                        Native.FILE_SYNCHRONOUS_IO_NONALERT | Native.FILE_OPEN_FOR_BACKUP_INTENT | Native.FILE_OPEN_REPARSE_POINT | FILE_NON_DIRECTORY_FILE);
                }
                if (status != STATUS_ACCESS_DENIED || !keep) break;
                keep = false;
            }
            if (status != 0) return Of(status, out win32Error);
            try
            {
                // FILE_STAT_BASIC_INFORMATION starts with the file ID followed by the
                // same dates, allocation and length as FILE_NETWORK_OPEN_INFORMATION.
                long* stat = stackalloc long[13];
                long* info = stat + 1;
                bool combined = false;
                if (tryStat && size >= 0 && fileId != 0)
                {
                    // Some network providers reject this information class. Pay for
                    // the failed probe once per folder worker, never once per file.
                    tryStat = combined = Native.NtQueryInformationFile(h, out var result, stat, 104, 77 /* FileStatBasicInformation */) == 0 &&
                        (long)result.Information >= 56 && stat[0] != 0;
                }
                if (!combined) status = Native.NtQueryInformationFile(h, out _, info, 56, FileNetworkOpenInformation);
                if (size >= 0)
                {
                    if (status != 0) return Of(status, out win32Error);
                    if (fileId != 0 && (combined ? stat[0] : Native.FileIdOf(h)) != fileId || info[5] != size ||
                        modified > 0 && info[2] != modified || created > 0 && info[0] != created) return Outcome.Changed;
                }
                long createdBefore = status == 0 ? info[0] : 0;
                // FILE_RENAME_INFORMATION: replace (no), a folder to move to (none: it stays), then the name alone
                int nameAt = IntPtr.Size == 8 ? 20 : 12, bytes = newName.Length * 2;
                // never shorter than the structure itself, which holds one character and is padded to a pointer:
                // Windows refuses a one-letter name given in fewer bytes (STATUS_INFO_LENGTH_MISMATCH)
                int length = Math.Max(nameAt + bytes, (nameAt + 2 + IntPtr.Size - 1) & ~(IntPtr.Size - 1));
                byte* rename = stackalloc byte[length];
                for (int k = 0; k < nameAt; k++) rename[k] = 0;
                *(int*)(rename + nameAt - 4) = bytes;
                fixed (char* to = newName) Buffer.MemoryCopy(to, rename + nameAt, bytes, bytes);
                status = NtSetInformationFile(h, out _, rename, (uint)length, FileRenameInformation);
                if (status != 0) return Of(status, out win32Error);
                // only where the new name brought another file's date with it: otherwise the file is left untouched
                if (keep && createdBefore > 0 && Native.NtQueryInformationFile(h, out _, info, 56, FileNetworkOpenInformation) == 0 && info[0] != createdBefore)
                {
                    long* basic = stackalloc long[5];
                    KeepCreated(basic, createdBefore);
                    NtSetInformationFile(h, out _, basic, 40, FileBasicInformation);
                }
                return Outcome.Done;
            }
            finally { Native.NtClose(h); }
        }

        /// <summary>
        /// Fills FILE_BASIC_INFORMATION to put back a renamed file's own creation time and leave the rest as it is (a
        /// time of 0 and attributes of 0 change nothing).  Windows keeps the creation time of a name that was just
        /// renamed away or deleted for 15 seconds, and gives it to the next file that takes that name ("tunnelling"):
        /// in a chain of renames (2 to 3, then 1 to 2) the files would swap creation dates, and Undo, which knows each
        /// file by its creation time too, would take them for other files and leave them where they are.
        /// </summary>
        internal static void KeepCreated(long* basic, long created)
        {
            for (int k = 0; k < 5; k++) basic[k] = 0;
            basic[0] = created;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, int kind, void* buffer, uint size);

        static Outcome Of(int status, out int win32Error)
        {
            win32Error = 0;
            switch (status)
            {
                case STATUS_OBJECT_NAME_NOT_FOUND: case STATUS_OBJECT_PATH_NOT_FOUND: case STATUS_DELETE_PENDING: case STATUS_FILE_IS_A_DIRECTORY: return Outcome.Gone;
                case STATUS_OBJECT_NAME_COLLISION: return Outcome.Taken;
                case STATUS_SHARING_VIOLATION: return Outcome.InUse;
                case Native.STATUS_NOT_SUPPORTED: case Native.STATUS_INVALID_PARAMETER: case Native.STATUS_INVALID_INFO_CLASS:
                case STATUS_INVALID_DEVICE_REQUEST: case STATUS_NOT_IMPLEMENTED: case STATUS_NOT_SAME_DEVICE: return Outcome.NotThisWay;
                default:
                    win32Error = RtlNtStatusToDosError(status);
                    return Outcome.Refused;
            }
        }

        internal static bool RenameHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle, string to)
        {
            string target = Organizer.Long(to);
            int nameAt = IntPtr.Size == 8 ? 20 : 12;
            var buffer = new byte[nameAt + target.Length * 2 + 2];
            fixed (byte* rename = buffer)
            fixed (char* name = target)
            {
                *(int*)(rename + nameAt - 4) = target.Length * 2;
                Buffer.MemoryCopy(name, rename + nameAt, target.Length * 2, target.Length * 2);
                return SetFileInformationByHandle(handle, 3, rename, (uint)buffer.Length);
            }
        }

        /// <summary>Open by full path and rename the verified handle, without replacement.</summary>
        internal static Outcome Plain(string from, string to, long size, long modified, long created, long fileId, out int win32Error,
            bool directory = false) => Plain(from, to, size, modified, created, fileId, out win32Error, out _, directory);

        internal static Outcome Plain(string from, string to, long size, long modified, long created, long fileId, out int win32Error,
            out Organizer.BY_HANDLE_FILE_INFORMATION moved, bool directory = false)
        {
            win32Error = 0;
            moved = default;
            // opened to set its times as well, to keep its creation time (KeepCreated); where that is not allowed, to rename it alone
            bool keep = true;
            string original = Organizer.Long(from);
            uint flags = Native.FILE_FLAG_OPEN_REPARSE_POINT | (directory ? Native.FILE_FLAG_BACKUP_SEMANTICS : 0);
            var handle = Native.CreateFileW(original, DELETE | Native.FILE_READ_ATTRIBUTES | FILE_WRITE_ATTRIBUTES, Native.FILE_SHARE_READ,
                IntPtr.Zero, Native.OPEN_EXISTING, flags, IntPtr.Zero);
            if (handle.IsInvalid && Marshal.GetLastWin32Error() == 5)
            {
                handle.Dispose();
                keep = false;
                handle = Native.CreateFileW(original, DELETE | Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ,
                    IntPtr.Zero, Native.OPEN_EXISTING, flags, IntPtr.Zero);
            }
            using var opened = handle;
            if (!handle.IsInvalid)
            {
                if (!Organizer.GetFileInformationByHandle(handle, out var info))
                {
                    win32Error = Marshal.GetLastWin32Error();
                    return Outcome.Refused;
                }
                if (directory != ((info.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) ||
                    fileId != 0 && fileId != (((long)info.IndexHigh << 32) | info.IndexLow) ||
                    created > 0 && created != info.CreationTime ||
                    !directory && (size >= 0 && size != (((long)info.SizeHigh << 32) | info.SizeLow) || modified > 0 && modified != info.LastWriteTime))
                    return Outcome.Changed;
                if (directory)
                {
                    if (fileId == 0 && created == 0) return Outcome.Changed;
                    if ((info.Attributes & (Native.FILE_ATTRIBUTE_REPARSE_POINT | Native.FILE_ATTRIBUTE_OFFLINE |
                        Native.FILE_ATTRIBUTE_SYSTEM | Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | Native.FILE_ATTRIBUTE_RECALL_ON_OPEN)) != 0)
                        return Outcome.Changed;
                    string final = Native.FinalPath(handle);
                    if (final == null) return Outcome.Changed;
                    // Windows names a folder on a network letter by its server, and one reached through a link by where it
                    // really is. It is the folder that was listed (checked above), and what has to stay is asked for that place.
                    if (!string.Equals(original, final, StringComparison.OrdinalIgnoreCase) && !Safety.IsOnMappedDrive(from, final))
                    {
                        string real = final.StartsWith(@"\\?\", StringComparison.Ordinal) && final.Length > 6 && final[5] == ':' ? final.Substring(4) : null;
                        if (real == null) return Outcome.Changed;
                        if (Safety.CannotRenameFolder(real) != null ||
                            Safety.CannotRenameFolder(Copy.CopyPlan.Join(Path.GetDirectoryName(real), FileTree.NameIn(to))) != null)
                        { win32Error = 5; return Outcome.Refused; }
                    }
                    if (Safety.CannotRenameFolder(from) != null || Safety.CannotRenameFolder(to) != null)
                    { win32Error = 5; return Outcome.Refused; }
                }
                if (RenameHandle(handle, to))
                {
                    moved = info;
                    // only where the new name brought another file's date with it: otherwise the file is left untouched
                    if (Organizer.GetFileInformationByHandle(handle, out var renamed))
                    {
                        moved = renamed;
                        if (keep && info.CreationTime > 0 && renamed.CreationTime != info.CreationTime)
                        {
                            long* basic = stackalloc long[5];
                            KeepCreated(basic, info.CreationTime);
                            if (SetFileInformationByHandle(handle, FileBasicInfo, basic, 40)) moved.CreationTime = info.CreationTime;
                        }
                    }
                    return Outcome.Done;
                }
            }
            win32Error = Marshal.GetLastWin32Error();
            switch (win32Error)
            {
                case 2: case 3: return Outcome.Gone;        // file or path not found
                case 80: case 183: return Outcome.Taken;    // file exists, already exists
                case 32: return Outcome.InUse;              // sharing violation
                default: return Outcome.Refused;
            }
        }
    }
}
