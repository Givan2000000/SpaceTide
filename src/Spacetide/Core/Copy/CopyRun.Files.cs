using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Spacetide.Core.Duplicates;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    internal sealed unsafe partial class CopyRun
    {
        const string Stopped = "Stopped.";
        readonly HashChoice _hashChoice = ContentHash.Preference;
        const string NotTheSame = "Verification failed: the copy does not match the original. The copy was removed, and the original was not changed.";
        // On SMB, bypassing the client cache alone does not ask the server to commit
        // the write. Small files request write-through. Large files flush once at the end.
        const uint FILE_WRITE_THROUGH = 0x2;
        uint DirectOptions => FILE_NO_INTERMEDIATE_BUFFERING | (_networkTarget ? FILE_WRITE_THROUGH : 0);
        const uint TargetAccess = FILE_WRITE_DATA | FILE_READ_DATA | FILE_WRITE_ATTRIBUTES | FILE_READ_ATTRIBUTES | DELETE | SYNCHRONIZE;

#if TESTS
        /// <summary>Tests: called with the file a block was just written to and the block's place in it, before it is
        /// read back - to write something else there, as a failing drive would.</summary>
        internal static Action<IntPtr, long, int> AfterWriteForTests;
        internal static Action AfterOlderCheckForTests;
#endif

        /// <summary>The attributes a copy is made with.  Read-only is given last, once the copy is whole and has its
        /// name: until then what is stored beside it can still be written, and a copy that cannot be finished can be
        /// removed on any drive.</summary>
        const uint Unfinished = Settable & ~Native.FILE_ATTRIBUTE_READONLY;

        /// <summary>One file, from its open folder into the open folder it goes to.</summary>
        void CopyOne(Worker w, int d, CopyPlan.Part part, int i, char* names, IntPtr sourceFolder, IntPtr targetFolder)
        {
            if ((part.Flags[i] & CopyPlan.Special) != 0 || _ownWay[d]) { CopySpecial(w, d, part, i, sourceFolder, targetFolder); return; }
            long planned = part.Size[i], before = w.Bytes;
            if (planned >= LargeFrom && _large != null)
            {
                _large.Add(new LargeJob { Folder = d, Part = part, Index = i });
                return;
            }
            if (_fat32 && planned >= 4L << 30)
            {
                w.Bytes += planned;
                Fail(w, d, part, i, "This file is too large. FAT32 drives only support files of up to 4 GB.");
                return;
            }
            // One of a few: several threads write it at once, as they do a large file.
            if (_spread && _spreadShort && planned >= SpreadFrom) { CopyLarge(w, d, part, i); return; }
            char* name = names + part.NameAt[i];
            int chars = part.NameLength[i];

#if TESTS
            bool time = w.Spent != null;
            long t0 = time ? System.Diagnostics.Stopwatch.GetTimestamp() : 0, t1 = 0, t2 = 0, t3 = 0, t4 = 0, t5 = 0;
#endif
            // A file that fits in one disk read can use the cache without a separate probe.
            // For longer reads, stop sampling as soon as one file has to come from the disk.
            bool probe = planned > _probeAbove && !_diskCold;
            int directAbove = _mixedDiskMove ? 1 << 20 : _block;
            int status = OpenSource(sourceFolder, name, chars, !probe && planned > directAbove, planned, out IntPtr source,
                out bool retain, out bool readDirect, probe);
#if TESTS
            if (time) t1 = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            if (status != 0)
            {
                w.Bytes += planned;
                Fail(w, d, part, i, "This file could not be opened: " + Message(status));
                return;
            }
            IntPtr target = IntPtr.Zero;
            string why = null;
            bool done = false;
            w.Before = before;
            try
            {
                if (!Query(source, out OpenInfo info)) { why = "This file could not be read."; return; }
                if (NeedsApproval(part, i) && !SourceMatches(d, i, source, info)) { why = SourceChanged; return; }
                if ((info.Attributes & OwnWay) != 0)
                {
                    // (it became one of those since it was listed)
                    Close(ref source);
                    CopySpecial(w, d, part, i, sourceFolder, targetFolder);
                    done = true;
                    return;
                }
                long size = info.Size;
                if (probe && size > _probeAbove)
                {
                    bool resident = IsResidentInCache(source, size, disk: true);
#if TESTS
                    if (_o.ForceColdSource) resident = false;
#endif
                    if (!resident)
                    {
                        _diskCold = true;
                        // A move needs the very handle that has delete access. Finish this file on it.
                        if (!retain && Create(source, "", FILE_READ_DATA | FILE_READ_ATTRIBUTES | SYNCHRONIZE, Native.FILE_SHARE_READ, FILE_OPEN,
                            FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE | FILE_SEQUENTIAL_ONLY | FILE_NO_INTERMEDIATE_BUFFERING,
                            0, 0, out IntPtr directSource) == 0)
                        {
                            Native.NtClose(source);
                            source = directSource;
                            readDirect = true;
                        }
                    }
                }
                int block = EnsureBuffer(w, size);
                // Finishing early (_writeBehind): a new file goes through Windows' memory from a size that suits the drive, as
                // File Explorer copies, and WriteCheck sends it to the drive once the copy has said it is done.
                bool buffered = _writeBehind && size >= _bufferedFrom && (info.Attributes & Native.FILE_ATTRIBUTE_READONLY) == 0 &&
                    ClashFor(part, i) is CopyClash.Skip or CopyClash.KeepBoth;
                bool direct = !buffered && _direct && (size >= _directFrom || (_directAligned && size > 0 && (size & (Sector - 1)) == 0));
                // From Windows' memory into Windows' memory the copy is two copies in memory: in pieces of 4 MiB the piece
                // read is still in the processor's cache when it is written, and a long buffer is never touched.
                if (buffered && !readDirect) block = Math.Min(block, LargeChunk);
                status = OpenTarget(d, part, i, targetFolder, name, chars, info, size, ref direct, out target, out string publish, out bool skip);
                if (skip) { part.Result[i] = CopyPlan.Skipped; w.Skipped++; w.Bytes = before + planned; done = true; return; }
                if (status != 0) { why = "The copy could not be created: " + Message(status); return; }
                // Files that live in the drive's index have no data of their own to send.
                int order = _waits || buffered && size >= _tiny && publish == null ? _writeOrder.Reserve() : -1;
#if TESTS
                if (time) t2 = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
#if NATIVE_PASTE
                if (_localNvme && !_verify && !buffered && size > 0 && size < block)
                    why = NativeBlock(w, source, target, block, (int)size, direct);
                else
#endif
                if (!_queueReads || !direct || !readDirect || size < (8 << 20) || size >= LargeFrom ||
                    !TryQueueReads(w, source, target, size, out why))
                    why = CopyData(w, source, !readDirect, target, size, direct, block);
#if TESTS
                if (time) t3 = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
                if (why == null && _o.Move && !_verify && !HasLength(target, size)) why = NotTheSame;
                if (why == null && CheckStreams(d)) why = CopyStreams(w, source, target, block, retain);
                // A stalled write can be the only block, including in the Explorer helper.
                // Check before publication even when there is no next read to see Stop.
                if (why == null && _ct.IsCancellationRequested) why = Stopped;
                if (why != null) return;
                // Set timestamps before flushing so they are persisted with the file flush and
                // never dirty NTFS $LogFile during a grouped flush wave.
                bool dateLeft = SetBasic(target, info.Created, info.Modified, 0) != 0;
                if (_pendingMoves != null && (direct || size == 0) && publish == null)
                {
                    // Only a new file, after its requested checks. Transfer ownership of
                    // both handles without introducing a close/reopen window.
                    int slot = System.Threading.Interlocked.Increment(ref _pendingCount) - 1;
                    _pendingMoves[slot] = new PendingMove
                    {
                        Source = source, Target = target, Folder = d, Index = i, Info = info, Retain = retain,
                        DateLeft = dateLeft, OnTargetVolume = _folderOnVolume != null && System.Threading.Volatile.Read(ref _folderOnVolume[d]) == 1
                    };
                    source = target = IntPtr.Zero;
                    w.Bytes = before + planned;
                    done = true;
                    return;
                }
                bool earlyMove = _skipMoveFlush && direct && publish == null;
                if (!earlyMove && (why = FinishWrite(target, d, publish == null)) != null) return;
                if (dateLeft) w.DatesLeft++;
                if (publish != null && (status = Publish(d, target, targetFolder, publish, info.Modified, ClashFor(part, i), out skip, i)) != 0)
                {
                    if (skip) { part.Result[i] = CopyPlan.Skipped; w.Skipped++; return; }
                    why = "The existing file could not be replaced: " + Message(status);
                    return;
                }
                CompleteFile(w, d, part, i, ref source, ref target, info, retain);
                if (buffered && publish == null) w.Buffered = true;
                if (order >= 0) Unconfirmed(target, order);
                if (earlyMove) w.EarlyMoves++;
                w.Bytes = before + planned;
                done = true;
            }
            finally
            {
                if (!done)
                {
                    if (CutShort) why = Stopped;
                    if (target != IntPtr.Zero) Unlink(target, 0);     // nothing half written is left behind
                    w.Bytes = w.Off ? before : why == Stopped ? Math.Min(w.Bytes, before + planned) : before + planned;   // (as a large file's)
                    if (w.Off) { Drop(w, part, i); w.Off = false; }
                    else if (why != Stopped && part.Result[i] != CopyPlan.Skipped) Fail(w, d, part, i, why ?? "This item was not copied.");
                }
                w.Before = -1;
#if TESTS
                if (time) t4 = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
                Close(ref target);
#if TESTS
                if (time) t5 = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
                Close(ref source);
#if TESTS
                if (t3 != 0)
                {
                    w.TimedFiles++;
                    w.Spent[0] += t1 - t0; w.Spent[1] += t2 - t1; w.Spent[2] += t3 - t2; w.Spent[3] += t4 - t3; w.Spent[4] += t5 - t4;
                    w.Spent[5] += System.Diagnostics.Stopwatch.GetTimestamp() - t5;
                }
#endif
            }
        }

        void CompleteFile(Worker w, int d, CopyPlan.Part part, int i, ref IntPtr source, ref IntPtr target, in OpenInfo info, bool retain)
        {
            if ((info.Attributes & Native.FILE_ATTRIBUTE_READONLY) != 0) SetBasic(target, 0, 0, info.Attributes & Settable);
            part.Size[i] = info.Size;                 // what was copied: a move holds the original against it
            part.Modified[i] = info.Modified;
            if (_o.Move) RememberMove(d, i, ref source, ref target, retain);
            part.Result[i] = CopyPlan.Copied;
            w.Files++;
            w.Written += info.Size;
        }

        // Keep other writers out through publication. Retrying with shared write access
        // can mix versions even if every individual block passes its read-back check.
        int OpenSource(IntPtr folder, char* name, int chars, bool direct, long size, out IntPtr source, out bool retain, bool probe = false)
            => OpenSource(folder, name, chars, direct, size, out source, out retain, out _, probe);

        int OpenSource(IntPtr folder, char* name, int chars, bool direct, long size, out IntPtr source, out bool retain, out bool openedDirect, bool probe = false)
        {
            // A reader can refuse delete access and still allow a copy.
            source = IntPtr.Zero;
            openedDirect = false;
            bool wantDirect = direct && !_o.Cached;
            retain = _o.Move && (KeepShortPairs || size >= (1 << 20)) && System.Threading.Volatile.Read(ref _retained) < MaxRetained &&
                ReadSource(folder, name, chars, wantDirect, DELETE, out source, out openedDirect, probe) == 0;
            if (retain) return 0;
            return ReadSource(folder, name, chars, wantDirect, 0, out source, out openedDirect, probe);
        }

        static int ReadSource(IntPtr folder, char* name, int chars, bool direct, uint extra, out IntPtr source, out bool openedDirect, bool probe = false)
        {
            const uint share = Native.FILE_SHARE_READ;
            // The residency samples are far apart. Do not trigger sequential cache read-ahead
            // until the source has been classified, or the first direct read repeats that I/O.
            const uint RandomAccess = 0x800;
            uint options = FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE | FILE_OPEN_REPARSE_POINT |
                (probe ? RandomAccess : FILE_SEQUENTIAL_ONLY);
            uint access = FILE_READ_DATA | FILE_READ_ATTRIBUTES | SYNCHRONIZE | extra;
            int status = Create(folder, name, chars, access, share, FILE_OPEN, options | (direct ? FILE_NO_INTERMEDIATE_BUFFERING : 0), 0, 0, out source);
            openedDirect = direct && status == 0;
            if (status == STATUS_INVALID_PARAMETER && direct)
                status = Create(folder, name, chars, access, share, FILE_OPEN, options, 0, 0, out source);
            return status;
        }

        /// <summary>
        /// Makes the file to write.  Its name is free: made under it at once.  Its name is taken: left
        /// (<paramref name="skip"/>), made under another name, or - to replace the file that is there - made under a
        /// temporary name that <paramref name="publish"/> then gives it in one step, once the copy is whole and checked,
        /// so the file that was there is never gone before its replacement is.
        /// </summary>
        int OpenTarget(int d, CopyPlan.Part part, int i, IntPtr folder, char* name, int chars, in OpenInfo info, long size, ref bool direct,
            out IntPtr target, out string publish, out bool skip)
        {
            publish = null;
            skip = false;
            uint options = FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE | FILE_SEQUENTIAL_ONLY | (direct ? DirectOptions : 0);
            uint attributes = info.Attributes & Unfinished;
            // a file that is to live in the index is given no room of its own
            long room = size < _tiny ? 0 : size;
            string renamed = NameThere(part, i);
            int status;
            // (the plan saw a file of this name, and it gives way: no need to find that out again)
            bool replaces = (part.Flags[i] & CopyPlan.There) != 0 && (_plan.Clash != CopyClash.KeepBoth || (part.Flags[i] & CopyPlan.Mine) != 0);
            if (replaces) status = STATUS_OBJECT_NAME_COLLISION;
            else
            {
                status = renamed == null
                    ? Create(folder, name, chars, TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE, options, attributes, room, out target)
                    : Create(folder, renamed, TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE, options, attributes, room, out target);
                if (direct && CannotWriteDirect(status))
                {
                    // a drive that takes nothing past the cache: this file and the ones after it go through it
                    options &= ~DirectOptions;
                    _direct = direct = false;
                    status = renamed == null
                        ? Create(folder, name, chars, TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE, options, attributes, room, out target)
                        : Create(folder, renamed, TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE, options, attributes, room, out target);
                }
                if (status != STATUS_OBJECT_NAME_COLLISION) return status;
            }
            target = IntPtr.Zero;

            string final = renamed ?? new string(name, 0, chars);
            var clash = ClashFor(part, i);
            if (clash == CopyClash.Skip) { skip = true; return 0; }
            if (clash == CopyClash.Replace || clash == CopyClash.ReplaceOlder || clash == CopyClash.Review)
            {
                publish = final;
                status = Create(folder, TempName(), TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE, options, attributes, room, out target);
                if (direct && CannotWriteDirect(status))
                {
                    options &= ~DirectOptions;
                    _direct = direct = false;
                    status = Create(folder, TempName(), TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE, options, attributes, room, out target);
                }
                return status;
            }
            foreach (string next in Numbered(d, final))
            {
                status = Create(folder, next, TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE, options, attributes, room, out target);
                if (direct && CannotWriteDirect(status))
                {
                    options &= ~DirectOptions;
                    _direct = direct = false;
                    status = Create(folder, next, TargetAccess, Native.FILE_SHARE_READ, FILE_CREATE, options, attributes, room, out target);
                }
                if (status == 0) RememberNumber(d, i, next);
                if (status != STATUS_OBJECT_NAME_COLLISION) return status;
            }
            return status;
        }

        bool CannotWriteDirect(int status)
        {
            const int NotSupported = unchecked((int)0xC00000BB), InvalidDeviceRequest = unchecked((int)0xC0000010);
            return status == STATUS_INVALID_PARAMETER || _networkTarget && (status == NotSupported || status == InvalidDeviceRequest);
        }

        // An editor can share delete access while still writing to the file. Its last-write time
        // can stay old until it closes. Request data access so Windows enforces our sharing mode.
        int OpenReplacement(IntPtr folder, string name, long? newerThan, Approval approval, out IntPtr prior, ref List<IntPtr> streams)
        {
            // An exclusive data reader also excludes a second replacement guard
            // between the identity check and rename. The rename needs delete sharing.
            int status = Create(folder, name, FILE_READ_DATA | FILE_READ_ATTRIBUTES | SYNCHRONIZE,
                Native.FILE_SHARE_DELETE, FILE_OPEN,
                FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_REPARSE_POINT | FILE_NON_DIRECTORY_FILE, 0, 0, out prior);
            if (status != 0) return status;
            if (_streamsTo && (status = HoldStreams(prior, ref streams)) != 0) return status;
            if (!Query(prior, out OpenInfo its)) return STATUS_INVALID_PARAMETER;
            if ((its.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 ||
                !approval.Matches(prior, its) || (newerThan.HasValue && its.Modified >= newerThan.Value))
                return STATUS_OBJECT_NAME_COLLISION;
#if TESTS
            if (_holdReplacement) AfterOlderCheckForTests?.Invoke();
#endif
            // Sharing delete permits another program to swap names while the streams are
            // being opened. Check that this name still identifies the file we examined.
            status = Create(folder, name, FILE_READ_ATTRIBUTES | SYNCHRONIZE, Native.FILE_SHARE_ALL, FILE_OPEN,
                FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_REPARSE_POINT | FILE_NON_DIRECTORY_FILE, 0, 0, out IntPtr current);
            if (status != 0) return status;
            try { return Query(current, out var info) && approval.Matches(current, info) ? 0 : STATUS_OBJECT_NAME_COLLISION; }
            finally { Close(ref current); }
        }

        // Both stream readers walk variable-length records returned by the filesystem.
        // Check the header, name and next record against the actual reply before using them.
        internal static bool StreamEntry(byte* entry, int left, out int next, out int chars, out bool primary)
        {
            next = chars = 0;
            primary = false;
            if (left < 24) return false;
            next = *(int*)entry;
            int size = *(int*)(entry + 4);
            if (size < 2 || size > 65532 || (size & 1) != 0 || size > left - 24 || *(long*)(entry + 8) < 0 ||
                next != 0 && ((next & 7) != 0 || next < 24 + size || next > left - 24)) return false;
            char* name = (char*)(entry + 24);
            if (name[0] != ':') return false;
            chars = size / 2;
            const string unnamed = "::$DATA";
            primary = chars == unnamed.Length;
            for (int i = 1; i < chars; i++)
            {
                if (name[i] == '\0' || name[i] == '\\' || name[i] == '/') return false;
                if (primary && name[i] != unnamed[i]) primary = false;
            }
            return true;
        }

        // Sharing checks for writes are per stream. Open each by its name relative to the
        // protected file, so an editor saving a side stream cannot lose its changes either.
        static int HoldStreams(IntPtr prior, ref List<IntPtr> held, bool marksOnly = false)
        {
            const int capacity = 1024;
            long* local = stackalloc long[capacity / sizeof(long)];
            byte* table = (byte*)local;
            IntPtr large = IntPtr.Zero;
            try
            {
                int length = capacity;
                int status = Native.NtQueryInformationFile(prior, out var io, table, (uint)length, FileStreamInformation);
                if (status == STATUS_BUFFER_OVERFLOW)
                {
                    length = LargeChunk;
                    large = Alloc(length);
                    table = (byte*)large;
                    status = Native.NtQueryInformationFile(prior, out io, table, (uint)length, FileStreamInformation);
                }
                if (status != 0) return status;
                long bytes = io.Information.ToInt64();
                if (bytes < 0 || bytes > length) return STATUS_INVALID_PARAMETER;
                if (bytes == 0) return 0;
                for (int offset = 0; ; )
                {
                    if (!StreamEntry(table + offset, (int)bytes - offset, out int next, out int chars, out bool unnamed))
                        return STATUS_INVALID_PARAMETER;
                    if (!unnamed)
                    {
                        char* name = (char*)(table + offset + 24);
                        // On a drive without streams the only permissible omissions are
                        // Windows download marks. Reject user data added after the copy.
                        if (marksOnly && !DownloadMark(new string(name, 0, chars))) return STATUS_INVALID_PARAMETER;
                        (held ??= new List<IntPtr>()).Add(IntPtr.Zero);
                        status = Create(prior, name, chars, FILE_READ_DATA | SYNCHRONIZE,
                            Native.FILE_SHARE_READ | Native.FILE_SHARE_DELETE, FILE_OPEN,
                            FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE, 0, 0, out IntPtr stream);
                        if (status != 0) return status;
                        held[held.Count - 1] = stream;
                    }
                    if (next == 0) return 0;
                    offset += next;
                }
            }
            finally
            {
                if (large != IntPtr.Zero) Native.VirtualFree(large, UIntPtr.Zero, Native.MEM_RELEASE);
            }
        }

        static void ReleaseGuard(ref IntPtr prior, ref List<IntPtr> held)
        {
            if (held != null)
            {
                foreach (IntPtr h in held) if (h != IntPtr.Zero) Native.NtClose(h);
                held = null;
            }
            Close(ref prior);
        }

        /// <summary>A part of a source of this size.  <paramref name="cached"/>: read through Windows' memory.</summary>
        int ReadPart(IntPtr source, bool cached, byte* data, int length, long at, long size, out Native.IO_STATUS_BLOCK io)
        {
#if NATIVE_PASTE
            if (cached && _quiet) return QuietRead(source, data, length, at, size, out io, ref _missing);
#endif
            return NtReadFile(source, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out io, data, (uint)length, &at, IntPtr.Zero);
        }

        /// <summary>A part of a target.  <paramref name="cached"/>: written into Windows' memory.</summary>
        int WritePart(IntPtr target, bool cached, byte* data, int length, long at, out Native.IO_STATUS_BLOCK io)
        {
#if NATIVE_PASTE
            if (cached && _quiet) return QuietWrite(target, data, length, at, out io);
#endif
            return NtWriteFile(target, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out io, data, (uint)length, &at, IntPtr.Zero);
        }

        static string TempName() => ".~" + Guid.NewGuid().ToString("N").Substring(0, 12) + PartEnding;

        /// <summary>The same file opened once more, to read it from the drive and not from Windows' memory.</summary>
        static int Reopen(IntPtr file, out IntPtr again) =>
            Create(file, "", FILE_READ_DATA | SYNCHRONIZE, Native.FILE_SHARE_ALL, FILE_OPEN,
                FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE | FILE_NO_INTERMEDIATE_BUFFERING, 0, 0, out again);

        /// <summary>Whether a file's data lies inside its record in the drive's index: it then has no whole cluster.</summary>
        bool InIndex(IntPtr file) => Query(file, out OpenInfo info) && (info.Allocated == 0 || info.Allocated % _cluster != 0);

        /// <summary>
        /// A file's data, block by block, and each block read back from the drive it was written to and compared
        /// byte for byte with what was read from the original, which is read once.  Returns null, or why the copy
        /// does not count.
        /// <para>Past the cache, a block is on the drive when its write returns, and is read back at once through the
        /// same handle.  On a spinning disk the blocks are read back in one run once all are written, and held against
        /// a checksum of each taken as it was read.  Through the cache, the file is sent to the drive first and opened
        /// once more past the cache to read it - except a file small enough to live in the drive's index, which no
        /// program can read from the drive by itself: that one is compared as Windows holds it.</para>
        /// </summary>
        string CopyData(Worker w, IntPtr source, bool cached, IntPtr target, long size, bool direct, int block)
        {
            if (size == 0) return _verify && !HasLength(target, 0) ? NotTheSame : null;
            bool single = size <= block, atOnce = _verify && direct && (single || !_spinning);
            long at = 0;
            int blocks = 0, status;
            Native.IO_STATUS_BLOCK io;
            for (;;)
            {
                status = ReadPart(source, cached, w.Data, block, at, size, out io);
                if (status == STATUS_END_OF_FILE) break;
                if (status != 0) return "This file could not be read: " + Message(status);
                int n = (int)(long)io.Information;
                if (n == 0) break;
                if (at + n > size) return "This file changed while it was being copied.";
                int length = n;
                if (direct && (n & (Sector - 1)) != 0)
                {
                    // past the cache a drive takes whole sectors: the rest of the last one is zeros, cut off below
                    length = (n + Sector - 1) & ~(Sector - 1);
                    for (byte* p = w.Data + n, end = w.Data + length; p < end; p++) *p = 0;
                }
                if (_verify && !atOnce && !single)
                {
                    w.Hashes ??= new ulong[64];
                    if (blocks == w.Hashes.Length) Array.Resize(ref w.Hashes, blocks * 2);
                    w.Hashes[blocks] = ContentHash.Hash(w.Data, n, _hashChoice);
                }
                // Windows takes a write through its memory at once only up to a few MiB: a longer one waits for the drive
                // (64 MiB to a hard drive: 1.5 s for 426 MiB, against 0.1 s in pieces of 4 MiB).
                int piece = direct || _networkTarget ? length : Math.Min(length, LargeChunk);
                for (int written = 0; written < length; written += piece)
                {
                    int part = Math.Min(piece, length - written);
                    status = WritePart(target, !direct, w.Data + written, part, at + written, out io);
                    if (status != 0) return "The copy could not be written: " + Message(status);
                    if ((long)io.Information != part) return "The copy could not be written in full.";
                }
#if TESTS
                AfterWriteForTests?.Invoke(target, at, length);
#endif
                if (atOnce)
                {
                    long back = at;
                    status = NtReadFile(target, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out io, w.Check, (uint)length, &back, IntPtr.Zero);
                    if (status != 0 || (long)io.Information < n || !Same(w.Data, w.Check, n)) return NotTheSame;
                    w.Checked += n;
                }
                blocks++;
                at += n;
                w.Bytes += n;
                if (TakenOff(w)) return Stopped;
                if (n < block) break;
                _o.Pause?.Wait(_ct);
                if (_ct.IsCancellationRequested) return Stopped;
            }
            if (at != size) return "This file changed while it was being copied.";
            if (_verify && !atOnce)
            {
                IntPtr check = target;
                if (!direct && !(size < _tiny && InIndex(target)))
                {
                    string why = Flush(target, dataOnly: true);
                    if (why != null) return why;
                    if (Reopen(target, out check) != 0) check = target;     // (a drive that reads nothing past the cache)
                }
                try
                {
                    long back = 0;
                    for (int k = 0; k < blocks; k++)
                    {
                        long pos = back;
                        status = NtReadFile(check, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out io, w.Check, (uint)block, &pos, IntPtr.Zero);
                        int n = status == 0 ? (int)Math.Min((long)io.Information, size - back) : 0;
                        if (n <= 0) return NotTheSame;
                        if (single ? !Same(w.Data, w.Check, n) : ContentHash.Hash(w.Check, n, _hashChoice) != w.Hashes[k]) return NotTheSame;
                        back += n;
                        w.Checked += n;
                        if (TakenOff(w) || _ct.IsCancellationRequested) return Stopped;
                    }
                    if (back != size) return NotTheSame;
                }
                finally
                {
                    if (check != target) Native.NtClose(check);
                }
            }
            if (direct && (size & (Sector - 1)) != 0 && (status = SetLength(target, size)) != 0)
                return "Space for the copy could not be allocated: " + Message(status);
            return _verify && !HasLength(target, size) ? NotTheSame : null;
        }

        [DllImport("ntdll.dll")]
        internal static extern int NtFlushBuffersFileEx(IntPtr file, uint flags, void* parameters, uint parametersSize, out Native.IO_STATUS_BLOCK io);

        static bool _noFlushEx;

        // Both the move barrier and the background write check can send a file's
        // data and metadata ahead. Older systems only have the full flush.
        internal static int FlushEx(IntPtr file, bool dataOnly)
        {
            const uint FLUSH_FLAGS_FILE_DATA_ONLY = 1, FLUSH_FLAGS_NO_SYNC = 2;
            if (!_noFlushEx)
            {
                uint flags = dataOnly ? FLUSH_FLAGS_FILE_DATA_ONLY : FLUSH_FLAGS_NO_SYNC;
                try { return NtFlushBuffersFileEx(file, flags, null, 0, out _); }
                catch (EntryPointNotFoundException) { _noFlushEx = true; }      // Windows 7
            }
            return STATUS_INVALID_PARAMETER;
        }

        // A new copy (nothing replaced) in a folder on the volume Barrier flushes is sent to the drive without its
        // own wait for the drive's cache: Barrier waits once for all of them before any original is removed.
        /// <summary>A file named before the drive confirmed it, for <see cref="WriteCheck"/>: its full name as it is now.</summary>
        void Unconfirmed(IntPtr target, int order)
        {
            using var handle = new Microsoft.Win32.SafeHandles.SafeFileHandle(target, false);
            _writeOrder.Record(order, Native.FinalPath(handle));
        }

        /// <summary>The end of a copy that waits for its drive (<see cref="_waits"/>): every file of it is sent there, and
        /// what the drive refuses, or takes with it when it is unplugged now, has failed.  False: stopped before that.</summary>
        bool WaitForDrive(CopyResult result)
        {
            if (_ct.IsCancellationRequested) return false;
            var files = _writeOrder.Finish();
            if (files == null || files.Count == 0)
            {
                // Folders and links alone: the drive stores them with a file made for that.
                long links = 0;
                foreach (var w in _workers) links += w.LinksCopied;
                string why = result.FoldersMade == 0 && links == 0 ? null : Barrier();
                if (_ct.IsCancellationRequested) return false;
                if (why == null) return true;
                _workers[0].Failed++;
                Problem(_plan.Target, NotWritten + why);
                return true;
            }
            var refused = WriteCheck.Wait(files, result.DiskSenders, _sendsApart, _ct);
            if (_ct.IsCancellationRequested) return false;
#if TESTS
            result.Waited = files.Count;
#endif
            _workers[0].Failed += refused.Count;
            foreach (var (path, why) in refused) Problem(path, NotWritten + why);
            return true;
        }

        const string NotWritten = "The drive could not finish writing the copy: ";

        string FinishWrite(IntPtr file, int d = -1, bool fresh = false) => !_flushEach ? null :
            Flush(file, dataOnly: false, noSync: fresh && d >= 0 && _folderOnVolume != null &&
                System.Threading.Volatile.Read(ref _folderOnVolume[d]) == 1);

        /// <summary>Sends what Windows still holds of a file to the drive.  <paramref name="dataOnly"/>: its data,
        /// for read-back.  <paramref name="noSync"/>: flush data and NTFS metadata to the volume device without
        /// issuing a per-file hardware cache sync — only used when the folder is confirmed on the destination
        /// volume and <see cref="Barrier"/> performs the final hardware flush before any original is removed.</summary>
        string Flush(IntPtr file, bool dataOnly, bool noSync = false)
        {
#if TESTS
            if (_o.FailFlush) file = IntPtr.Zero;
#endif
            if ((dataOnly || noSync) && FlushEx(file, dataOnly) == 0)
            {
                if (!dataOnly)
                {
                    _usedNoSync = true;
#if TESTS && NATIVE_PASTE
                    System.Threading.Interlocked.Increment(ref NativeFlushed);
#endif
                }
                return null;
            }
            int status = NtFlushBuffersFile(file, out _);
#if TESTS && NATIVE_PASTE
            if (status == 0 && !dataOnly) System.Threading.Interlocked.Increment(ref NativeFlushed);
#endif
            return status == 0 ? null : NotWritten + Message(status);
        }

        // ------------------------------------------------------------------ data stored beside a file's own

        static bool DownloadMark(string stream) =>
            string.Equals(stream, ":Zone.Identifier:$DATA", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(stream, ":SmartScreen:$DATA", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// What is stored beside a file's own data (named streams: where a download came from, a program's notes)
        /// goes with it, and is read back too.  A drive that keeps nothing beside a file (exFAT, FAT32) gets the file
        /// without it on a copy. A move cannot discard named data other than Windows' download marks.
        /// </summary>
        string CopyStreams(Worker w, IntPtr source, IntPtr target, int block, bool retain)
        {
            int capacity = Math.Min(block, 1024);
            int status = Native.NtQueryInformationFile(source, out var io, w.Check, (uint)capacity, FileStreamInformation);
            if (status == STATUS_BUFFER_OVERFLOW && w.Pool == null && block < _block) block = EnsureBuffer(w, _block);
            if (status == STATUS_BUFFER_OVERFLOW && block > capacity)
            {
                capacity = block;
                // Keep the original stream listing limit even with smaller data blocks.
                // The reader has joined, so its second buffer can grow independently.
                int listingLimit = Math.Max(_largeChunk, LargeChunk);
#if NATIVE_PASTE
                if (_rollingHints) listingLimit = Math.Max(listingLimit, 8 << 20);
#endif
                if (w.Pool != null && block < listingLimit)
                {
                    IntPtr larger = Alloc(listingLimit);
                    Native.VirtualFree(w.Pool[1], UIntPtr.Zero, Native.MEM_RELEASE);
                    w.Pool[1] = larger;
                    w.Check = (byte*)larger;
                    capacity = listingLimit;
                }
                status = Native.NtQueryInformationFile(source, out io, w.Check, (uint)capacity, FileStreamInformation);
            }
            if (status != 0) return "The extra data stored with this file could not be read: " + Message(status);
            const string invalid = "The list of extra data stored with this file is damaged.";
            long length = io.Information.ToInt64();
            if (length == 0) return null;
            if (length < 0 || length > capacity) return invalid;
            List<(string Name, long Size)> streams = null;
            for (int offset = 0; ;)
            {
                byte* entry = w.Check + offset;
                if (!StreamEntry(entry, (int)length - offset, out int next, out int chars, out bool unnamed)) return invalid;
                if (!unnamed)
                    (streams ??= new List<(string, long)>()).Add((new string((char*)(entry + 24), 0, chars), *(long*)(entry + 8)));
                if (next == 0) break;
                offset += next;
            }
            if (streams == null) return null;
            bool lost = false;
            long counted = w.Bytes;
            foreach (var (stream, size) in streams)
            {
                if (!_streamsTo)
                {
                    if (DownloadMark(stream)) continue;
                    if (_o.Move) return "The destination drive does not support the extra data stored with this file (" + StreamName(stream) + ").";
                    lost = true;
                    continue;
                }
                // written and read back as a file of its size is
                if (w.Pool == null && size >= block && block < _block) block = EnsureBuffer(w, size);
                bool direct = _direct && !_networkTarget && size >= _directFrom;
                const uint options = FILE_SYNCHRONOUS_IO_NONALERT | FILE_NON_DIRECTORY_FILE;
                // Our retained primary handle already has delete access and denies other deleters.
                uint share = Native.FILE_SHARE_READ | (retain ? Native.FILE_SHARE_DELETE : 0);
                status = Create(source, stream, FILE_READ_DATA | SYNCHRONIZE, share, FILE_OPEN, options, 0, 0, out IntPtr from);
                if (status != 0) return "The extra data stored with this file (" + StreamName(stream) + ") could not be read: " + Message(status);
                status = Create(target, stream, FILE_WRITE_DATA | FILE_READ_DATA | FILE_READ_ATTRIBUTES | SYNCHRONIZE, Native.FILE_SHARE_READ | Native.FILE_SHARE_DELETE, FILE_OPEN_IF,
                    options | (direct ? FILE_NO_INTERMEDIATE_BUFFERING : 0), 0, 0, out IntPtr to);
                try
                {
                    if (status != 0) return "The extra data stored with this file (" + StreamName(stream) + ") could not be written: " + Message(status);
                    string why = CopyData(w, from, true, to, size, direct, block);
                    w.Bytes = counted;      // (the bar counts a file's own data)
                    if (why != null) return why == NotTheSame || why == Stopped ? why : "The extra data stored with this file (" + StreamName(stream) + "): " + why;
                    if ((why = FinishWrite(to)) != null) return why;
#if TESTS
                    // The primary file length excludes these streams. Use their declared
                    // lengths as the independent expectation for the read-back counter.
                    w.StreamBytes += size;
#endif
                }
                finally
                {
                    Close(ref from);
                    Close(ref to);
                }
            }
            if (lost) w.StreamsLost++;
            return null;
        }

        /// <summary>"notes" for ":notes:$DATA".</summary>
        static string StreamName(string stream)
        {
            string name = stream.TrimStart(':');
            int end = name.IndexOf(':');
            return end < 0 ? name : name.Substring(0, end);
        }
    }
}
