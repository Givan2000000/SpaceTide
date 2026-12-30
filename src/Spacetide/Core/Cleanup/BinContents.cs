using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Recover;
using Spacetide.Core.Rename;

namespace Spacetide.Core.Cleanup
{
    /// <summary>One user's reviewed items on one local NTFS volume. Only the bin knows their names.
    /// The original path inside a note is never a deletion target.</summary>
    internal sealed class BinContents
    {
        readonly string _root, _sid;
        readonly uint _serial;
        readonly long _folder, _reviewed;
        readonly List<FolderEntry> _entries;
        readonly List<(int Note, int Data)> _pairs;
        readonly object _hardLinks = new object();
        readonly int _threads, _folders;
        int _spare, _gone;

        internal int Count => _pairs.Count;
        /// <summary>How many of them went, also when it was stopped or could not get them all.</summary>
        internal int Gone => _gone;

        BinContents(string root, string sid, uint serial, long folder, List<FolderEntry> entries,
            List<(int, int)> pairs, int folders, int threads)
        {
            _root = root;
            _sid = sid;
            _serial = serial;
            _folder = folder;
            _reviewed = DateTime.UtcNow.ToFileTimeUtc();
            _entries = entries;
            _pairs = pairs;
            _folders = folders;
            _threads = threads;
        }

        internal static BinContents Review(string root, string sid, CancellationToken stop, long expected)
        {
            if (!VolumeInfo.IsLetterRoot(root) || root.Length != 3 || sid == null) return null;
            var drive = VolumeInfo.Query(root);
            if (drive.Kind != DriveKind.Fixed || !drive.IsNtfs || drive.Serial == 0) return null;
            return Read(root, sid, drive.Serial, drive.SeekPenalty == false ? Math.Min(Environment.ProcessorCount, 8) : 2, stop, expected);
        }

#if TESTS
        internal static BinContents Sample(string root, int threads) =>
            Path.GetFullPath(root).TrimEnd('\\') == Path.GetPathRoot(root).TrimEnd('\\') ? null :
            Read(root, RecycleBinList.UserSid(), VolumeInfo.ForPath(root).Serial, threads, default);
#endif

        static BinContents Read(string root, string sid, uint serial, int threads, CancellationToken stop, long expected = 0)
        {
            using var bin = OpenBin(root, sid, serial, out long id);
            if (bin == null) return null;
            // Allow for two names per item, desktop.ini and a few unmatched names.
            // Windows' count only sizes the list. Always read and check the actual pairs.
            int capacity = expected >= 16 && expected <= 4_194_304 ? (int)expected * 2 + 8 : 0;
            var entries = FolderListing.List(bin.DangerousGetHandle(), ct: stop, capacity: capacity);
            if (entries == null) return null;
            var pairs = new List<(int, int)>(entries.Count / 2);
            string Next(ref int index, char kind)
            {
                while (++index < entries.Count)
                {
                    if ((index & 4095) == 0) stop.ThrowIfCancellationRequested();
                    string name = entries[index].Name;
                    if (name.Length < 8 || name[0] != '$' || name[1] != kind || name.Length > 8 && name[8] != '.') continue;
                    if (kind == 'R') return name;
                    int j = 2;
                    while (j < 8 && char.IsLetterOrDigit(name[j])) j++;
                    if (j == 8) return name;
                }
                return null;
            }

            // NTFS usually lists notes and payloads in the same order. Index only
            // the exceptions, so a single orphan doesn't make a table of the whole bin.
            Dictionary<string, int> waiting = null;
            int folders = 0, note = -1, item = -1;
            string a = Next(ref note, 'I'), b = Next(ref item, 'R');
            while (a != null || b != null)
            {
                if ((a == null || b == null) && (waiting == null || waiting.Count == 0)) break;
                int i = note, payload = item;
                int order = a == null ? 1 : b == null ? -1 :
                    string.CompareOrdinal(a, 2, b, 2, Math.Max(a.Length, b.Length) - 2);
                if (order <= 0) a = Next(ref note, 'I');
                if (order >= 0) b = Next(ref item, 'R');
                if (order != 0)
                {
                    int here = order < 0 ? i : payload;
                    string key = entries[here].Name.Substring(2);
                    waiting ??= new Dictionary<string, int>(StringComparer.Ordinal);
                    if (!waiting.TryGetValue(key, out int earlier))
                    {
                        if (i < entries.Count && payload < entries.Count) waiting.Add(key, here);
                        continue;
                    }
                    waiting.Remove(key);
                    if (entries[earlier].Name[1] == entries[here].Name[1]) continue;
                    if (order < 0) payload = earlier;
                    else i = earlier;
                }
                pairs.Add((i, payload));
                if (entries[payload].IsFolder)
                {
                    pairs[pairs.Count - 1] = pairs[folders];
                    pairs[folders++] = (i, payload);
                }
            }
            return new BinContents(root, sid, serial, id, entries, pairs, folders, threads);
        }

        // Pin the user folder, reject a junction anywhere above it, and check the volume and the
        // actual folder again after the question. A swapped drive or a restored item must stay untouched.
        static SafeFileHandle OpenBin(string root, string sid, uint serial, out long id)
        {
            id = 0;
            if (string.IsNullOrEmpty(sid) || serial == 0) return null;
            string path = Path.Combine(root, "$Recycle.Bin");
            using var parent = Native.CreateFileW(Organize.Organizer.Long(path), Native.FILE_TRAVERSE | Native.FILE_READ_ATTRIBUTES,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING,
                Native.FILE_FLAG_OPEN_REPARSE_POINT | Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
            if (parent.IsInvalid || !RawFiles.GetFileInformationByHandle(parent, out var top) ||
                (top.Attributes & (Native.FILE_ATTRIBUTE_DIRECTORY | Native.FILE_ATTRIBUTE_REPARSE_POINT)) != Native.FILE_ATTRIBUTE_DIRECTORY ||
                !ScannedDelete.AtLocation(parent, path, true)) return null;
            var bin = Child(parent, sid, Native.FILE_LIST_DIRECTORY, true, false);
            if (bin == null) return null;
            bool keep = false;
            try
            {
                string expected = Path.Combine(path, sid);
                if (!RawFiles.GetFileInformationByHandle(bin, out var info) || info.VolumeSerialNumber != serial ||
                    (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 || !ScannedDelete.AtLocation(bin, expected, true) ||
                    Directory.GetAccessControl(expected, AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier))?.Value != sid) return null;
                id = ((long)info.IndexHigh << 32) | info.IndexLow;
                if (id == 0) return null;
                keep = true;
                return bin;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            { return null; }
            finally { if (!keep) bin.Dispose(); }
        }

        static unsafe SafeFileHandle Child(SafeFileHandle parent, string leaf, uint access, bool directory, bool remove)
        {
            if (leaf.Length == 0 || leaf.Length > Native.MaxNameChars || leaf == "." || leaf == ".." ||
                leaf.IndexOf('\\') >= 0 || leaf.IndexOf('/') >= 0 || leaf.IndexOf(':') >= 0) return null;
            fixed (char* p = leaf)
            {
                var name = new Native.UNICODE_STRING { Length = (ushort)(leaf.Length * 2), MaximumLength = (ushort)(leaf.Length * 2), Buffer = (IntPtr)p };
                var oa = new Native.OBJECT_ATTRIBUTES { Length = sizeof(Native.OBJECT_ATTRIBUTES), RootDirectory = parent.DangerousGetHandle(),
                    ObjectName = (IntPtr)(&name), Attributes = 0x1000 /* OBJ_DONT_REPARSE */ };
                int status = Native.NtOpenFile(out IntPtr h, access | Native.FILE_READ_ATTRIBUTES | Native.SYNCHRONIZE | (remove ? 0x10000u : 0),
                    ref oa, out _, Native.FILE_SHARE_READ, Native.FILE_SYNCHRONOUS_IO_NONALERT | Native.FILE_OPEN_REPARSE_POINT |
                    (directory ? Native.FILE_DIRECTORY_FILE : 0x40u /* FILE_NON_DIRECTORY_FILE */));
                GC.KeepAlive(parent);
                return status == 0 ? new SafeFileHandle(h, true) : null;
            }
        }

        // A link is opened as the link it is: what it points to is neither opened nor listed.
        SafeFileHandle Open(SafeFileHandle parent, in FolderEntry entry, bool note, out long reclaimable, bool singleLink = false)
        {
            reclaimable = 0;
            if (entry.IsCloudOnly || entry.FileId == 0 || note && (entry.IsLink || entry.IsFolder || entry.Size < 28 || entry.Size > 65564)) return null;
            var file = Child(parent, entry.Name, note || entry.IsFolder && !entry.IsLink ? Native.FILE_READ_DATA : 0, entry.IsFolder, true);
            if (file == null) return null;
            // Directory listings can carry an older last-write time than the directory itself.
            // The handle must still identify the same folder, unchanged since review.
            if (RawFiles.GetFileInformationByHandle(file, out var info) && info.VolumeSerialNumber == _serial &&
                ((long)info.IndexHigh << 32 | info.IndexLow) == entry.FileId && info.CreationTime == entry.Created &&
                ((info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 && !CloudFiles.IsTagged(file)) == entry.IsLink &&
                (entry.IsFolder ? info.LastWriteTime <= _reviewed : info.LastWriteTime == entry.Modified &&
                    ((long)info.SizeHigh << 32 | info.SizeLow) == entry.Size) && (!(note || singleLink) || info.Links == 1))
            {
                if (info.Links == 1) reclaimable = entry.Size;
                return file;
            }
            file.Dispose();
            return null;
        }

        unsafe bool Valid(SafeFileHandle file, int length, in FolderEntry data, ref byte[] buffer)
        {
            if (buffer == null || buffer.Length < length) buffer = new byte[Math.Max(length, 1024)];
            fixed (byte* bytes = buffer)
                return Native.ReadFile(file, bytes, (uint)length, out uint got, null) && got == length &&
                    RecycleBinList.OnDrive(buffer, length, _root[0], out long size, out long at) &&
                    (data.IsFolder || data.IsLink || size == data.Size) && at > 0 && at <= _reviewed;
        }

        internal bool Empty(CleanupRunner.Progress progress, CancellationToken stop)
        {
            using var bin = OpenBin(_root, _sid, _serial, out long id);
            if (bin == null || id != _folder) return false;
            int failures = _gone = 0;
            _spare = _threads - 1;
            var buffers = new byte[_threads][];
            SafeFileHandle ReadNote(int i, int slot)
            {
                var pair = _pairs[i];
                var entry = _entries[pair.Note];
                var note = Open(bin, entry, true, out _);
                if (note == null) return null;
                bool valid = false;
                try
                {
                    valid = Valid(note, (int)entry.Size, _entries[pair.Data], ref buffers[slot]);
                    return valid ? note : null;
                }
                finally { if (!valid) note.Dispose(); }
            }

            void RemovePair(int i, SafeFileHandle note)
            {
                // A failed or stopped item keeps the information needed to restore what is left.
                bool gone = note != null && Remove(bin, _entries[_pairs[i].Data], progress, stop);
                if (gone) Interlocked.Increment(ref _gone);
                if (!gone || !ScannedDelete.UnlinkHandle(note)) Interlocked.Increment(ref failures);
            }

            void Pair(int i, int slot)
            {
                WorkPause.Point(stop);
                stop.ThrowIfCancellationRequested();
                using var note = ReadNote(i, slot);
                RemovePair(i, note);
            }

            // Loose items share one directory. One writer removes them while a
            // spare worker can check the next restore notes under the same locks.
            Each(_folders + (Count > _folders ? 1 : 0), (i, slot) =>
            {
                if (i < _folders) Pair(i, slot);
                else if (Count - _folders >= 2048 && CanReadAhead)
                {
                    int reader = slot;
                    CheckAhead(_folders, Count, j => ReadNote(j, reader), RemovePair, stop);
                }
                else for (int j = _folders; j < Count; j++) Pair(j, slot);
            }, stop);
            return failures == 0;
        }

        // A few large folders often hold nearly everything in a bin. Lend idle
        // workers to their next batch as soon as the other folders finish.
        void Each(int count, Action<int, int> visit, CancellationToken stop)
        {
            int first = 0, spare, take;
            while (true)
            {
                spare = Volatile.Read(ref _spare);
                take = Math.Min(spare, count - first - 1);
                if (take > 0)
                {
                    if (Interlocked.CompareExchange(ref _spare, spare - take, spare) == spare) break;
                }
                else
                {
                    if (first == count) return;
                    visit(first++, 0);
                }
            }
            int next = first - 1, running = take + 1;
            Parallel.For(0, running, new ParallelOptions { CancellationToken = stop }, slot =>
            {
                try
                {
                    int i;
                    while ((i = Interlocked.Increment(ref next)) < count) visit(i, slot);
                }
                finally
                {
                    // The last one returns to the calling loop with its own slot.
                    if (Interlocked.Decrement(ref running) != 0) Interlocked.Increment(ref _spare);
                }
            });
        }

        bool Remove(SafeFileHandle parent, in FolderEntry entry, CleanupRunner.Progress progress, CancellationToken stop,
            List<FolderEntry> entries = null)
        {
            WorkPause.Point(stop);
            stop.ThrowIfCancellationRequested();
            var file = Open(parent, entry, false, out long reclaimable);
            if (file == null) return false;
            if (!entry.IsFolder && reclaimable == 0 && entry.Size > 0 && _threads > 1)
            {
                // Two folders can hold names for the same file. Close one before
                // checking if the next name is the last one left.
                lock (_hardLinks)
                using (file)
                {
                    stop.ThrowIfCancellationRequested();
                    return RawFiles.GetFileInformationByHandle(file, out var info) &&
                        Drop(file, entry, info.Links == 1 ? entry.Size : 0, progress);
                }
            }
            using (file)
            {
                if (entry.IsFolder && !entry.IsLink && !EmptyFolder(file, progress, stop, entries)) return false;
                stop.ThrowIfCancellationRequested();
                return Drop(file, entry, reclaimable, progress);
            }
        }

        static bool Drop(SafeFileHandle file, in FolderEntry entry, long reclaimable, CleanupRunner.Progress progress)
        {
            if (!ScannedDelete.UnlinkHandle(file)) return false;
            if (!entry.IsFolder)
            {
                Interlocked.Increment(ref progress.Files);
                Interlocked.Add(ref progress.Bytes, reclaimable);
                Interlocked.Add(ref progress.Handled, entry.Size);
            }
            return true;
        }

        bool CanReadAhead => _threads >= 4 && Volatile.Read(ref _spare) == _threads - 1;

        // Keep just two blocks open. Join the reader even on Stop before
        // changing slots or releasing any handles it opened.
        static void CheckAhead(int from, int end, Func<int, SafeFileHandle> open,
            Action<int, SafeFileHandle> use, CancellationToken stop)
        {
            const int Block = 64;
            var held = new SafeFileHandle[2 * Block];
            var pause = WorkPause.Current;
            int slot = 0;

            void Prepare(int first, int at)
            {
                for (int i = first; i < end && i < first + Block; i++, at++)
                {
                    pause?.Wait(stop);
                    stop.ThrowIfCancellationRequested();
                    held[at] = open(i);
                }
            }

            void Finish()
            {
                for (int i = from, at = slot; i < end && i < from + Block; i++, at++)
                {
                    pause?.Wait(stop);
                    stop.ThrowIfCancellationRequested();
                    using var child = held[at];
                    held[at] = null;
                    use(i, child);
                }
            }

            Action prepareNext = () => Prepare(from + Block, Block - slot);
            try
            {
                Prepare(from, 0);
                for (; from + Block < end; from += Block, slot = Block - slot)
                {
                    var next = Task.Run(prepareNext, stop);
                    try { Finish(); }
                    finally { next.GetAwaiter().GetResult(); }
                }
                Finish();
            }
            finally { foreach (var handle in held) handle?.Dispose(); }
        }

        // A long flat folder has only one directory index. Let one worker update
        // it while another opens and checks the next files against writers.
        bool Flat(SafeFileHandle parent, List<FolderEntry> list, CleanupRunner.Progress progress, CancellationToken stop)
        {
            bool all = true;
            List<int> retry = null;
            CheckAhead(0, list.Count, i =>
            {
                var child = list[i];
                return child.Created <= _reviewed && child.Modified <= _reviewed
                    ? Open(parent, child, false, out _, singleLink: true) : null;
            }, (i, handle) =>
            {
                var child = list[i];
                if (handle != null)
                {
                    if (!Drop(handle, child, child.Size, progress)) all = false;
                }
                else if (child.Created > _reviewed || child.Modified > _reviewed) all = false;
                else (retry ??= new List<int>()).Add(i);
            }, stop);
            // Only the last name frees the file's space. Check link counts
            // in order once no other name is held open by this batch.
            if (retry != null)
                foreach (int i in retry)
                    if (!Remove(parent, list[i], progress, stop)) all = false;
            return all;
        }

        bool EmptyFolder(SafeFileHandle file, CleanupRunner.Progress progress, CancellationToken stop, List<FolderEntry> entries)
        {
            try { RuntimeHelpers.EnsureSufficientExecutionStack(); }
            catch (InsufficientExecutionStackException) { return false; }
            int stayed = 0, seen = 0;
            void Batch(List<FolderEntry> list)
            {
                // Stay serial for short folders and when other folders need workers.
                if (seen < 16384) seen += list.Count;
                else if (list.Count >= 512 && CanReadAhead && !list.Exists(child => child.IsFolder))
                {
                    if (!Flat(file, list, progress, stop)) stayed = 1;
                    return;
                }
                // One writer for a directory's index. Keep just its subfolders at the
                // front of this batch so their independent indexes can run in parallel.
                int folders = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var child = list[i];
                    if (child.Created > _reviewed || child.Modified > _reviewed)
                    {
                        stayed = 1;
                        continue;
                    }
                    if (child.IsFolder)
                    {
                        if (i != folders) list[folders] = child;
                        folders++;
                    }
                    else if (!Remove(file, child, progress, stop)) Volatile.Write(ref stayed, 1);
                }
                if (folders == 0) return;
                // Only siblings share storage. Each slot processes one child at
                // a time, and deeper levels keep their own lists.
                var children = new List<FolderEntry>[Math.Min(folders, _threads)];
                Each(folders, (i, slot) =>
                {
                    var buffer = children[slot] ??= new List<FolderEntry>();
                    if (!Remove(file, list[i], progress, stop, buffer)) Volatile.Write(ref stayed, 1);
                }, stop);
            }
            return FolderListing.Batches(file.DangerousGetHandle(), stop, Batch, entries) && stayed == 0;
        }
    }
}
