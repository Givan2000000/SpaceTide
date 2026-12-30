using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    internal sealed unsafe partial class CopyRun
    {
#if TESTS
        internal static Action<string> AfterWindowsCopyForTests;
        internal static Action<long> WindowsProgressForTests;
#endif
        delegate uint CopyProgressRoutine(long total, long done, long streamSize, long streamDone, uint stream, uint reason,
            IntPtr source, IntPtr destination, IntPtr data);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
#if NATIVE_PASTE
        // (a function's address, not a delegate: what makes code for one at run time would be 27 KB more in the paste helper)
        static extern bool CopyFileExW(string existing, string newName,
            delegate* unmanaged<long, long, long, long, uint, uint, IntPtr, IntPtr, IntPtr, uint> progress, IntPtr data, ref int cancel, uint flags);

        [UnmanagedCallersOnly]
        static uint Progress(long total, long done, long streamSize, long streamDone, uint stream, uint reason,
            IntPtr source, IntPtr destination, IntPtr data) =>
            ((CopyProgressRoutine)GCHandle.FromIntPtr(data).Target)(total, done, streamSize, streamDone, stream, reason, source, destination, data);

        static bool CopyFileExW(string existing, string newName, CopyProgressRoutine progress, ref int cancel, uint flags)
        {
            var held = GCHandle.Alloc(progress);
            try { return CopyFileExW(existing, newName, &Progress, GCHandle.ToIntPtr(held), ref cancel, flags); }
            finally { held.Free(); }
        }
#else
        static extern bool CopyFileExW(string existing, string newName, CopyProgressRoutine progress, IntPtr data, ref int cancel, uint flags);

        static bool CopyFileExW(string existing, string newName, CopyProgressRoutine progress, ref int cancel, uint flags)
        {
            bool copied = CopyFileExW(existing, newName, progress, IntPtr.Zero, ref cancel, flags);
            GC.KeepAlive(progress);
            return copied;
        }
#endif

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFileAttributesW(string path);

        [StructLayout(LayoutKind.Sequential)]
        struct FileIdentity
        {
            internal ulong Volume, Low, High;
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        static extern bool GetFileInformationByHandleEx(IntPtr file, int kind, out FileIdentity id, uint bytes);

        // Capture the identity on the destination handle supplied by CopyFileEx. When
        // Windows closes it, a path alone no longer tells us which file we can remove.
        internal static (ulong, ulong, ulong)? WindowsCopyId(IntPtr file)
        {
            const int FileIdInfo = 18;
            if (GetFileInformationByHandleEx(file, FileIdInfo, out var id, (uint)sizeof(FileIdentity)) &&
                (id.Low | id.High) != 0) return (id.Volume, id.Low, id.High);
            using var borrowed = new Microsoft.Win32.SafeHandles.SafeFileHandle(file, false);
            var legacy = Duplicates.RawFiles.Identity(borrowed);
            return legacy.HasValue ? (legacy.Value.Item1, legacy.Value.Item2, 0UL) : null;
        }

        /// <summary>Which folder a path leads to now, for a program that is started later (ShellIntegration.PasteNotes): empty for
        /// one that is not there, or of which Windows does not say.</summary>
        internal static string FolderId(string path)
        {
            using var folder = Native.CreateFileW(Organize.Organizer.Long(path), FILE_READ_ATTRIBUTES, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
            return folder.IsInvalid ? "" : AsText(WindowsCopyId(folder.DangerousGetHandle()));
        }

        internal static string AsText((ulong Volume, ulong Low, ulong High)? id) =>
            id is { } known ? known.Volume.ToString("x") + "-" + known.Low.ToString("x") + "-" + known.High.ToString("x") : "";

        // CopyFileEx accepts paths. Check its actual handles against the names relative
        // to the folders that were listed, before letting Windows transfer any data.
        static bool MatchesName(IntPtr folder, string name, (ulong, ulong, ulong)? expected, bool follow = false)
        {
            uint options = FILE_NON_DIRECTORY_FILE | FILE_SYNCHRONOUS_IO_NONALERT | (follow ? 0 : FILE_OPEN_REPARSE_POINT);
            if (!expected.HasValue || Create(folder, name, FILE_READ_ATTRIBUTES | SYNCHRONIZE, Native.FILE_SHARE_ALL,
                FILE_OPEN, options, 0, 0, out var actual) != 0) return false;
            try { return WindowsCopyId(actual) == expected; }
            finally { Close(ref actual); }
        }

        static int HoldWindowsCopy(string path, (ulong, ulong, ulong)? expected, bool flush, out IntPtr file, out uint attributes)
        {
            const uint options = FILE_SYNCHRONOUS_IO_NONALERT | FILE_OPEN_REPARSE_POINT | FILE_NON_DIRECTORY_FILE;
            const uint access = FILE_READ_ATTRIBUTES | FILE_WRITE_ATTRIBUTES | SYNCHRONIZE;
            file = IntPtr.Zero;
            attributes = 0;
            if (!expected.HasValue) return STATUS_INVALID_PARAMETER;
            IntPtr readOnly = IntPtr.Zero;
            string name = NtPath(path);
            try
            {
                // A move must flush the data. Windows may already have marked the copy
                // read-only. Change and restore that bit on the same, identified object.
                if (flush && (GetFileAttributesW(path) & Native.FILE_ATTRIBUTE_READONLY) != 0)
                {
                    int opened = Create(IntPtr.Zero, name, access, Native.FILE_SHARE_ALL, FILE_OPEN, options, 0, 0, out readOnly);
                    if (opened != 0) return opened;
                    if (WindowsCopyId(readOnly) != expected || !Query(readOnly, out var info)) return STATUS_OBJECT_NAME_COLLISION;
                    attributes = info.Attributes & Settable;
                    uint writable = attributes & ~Native.FILE_ATTRIBUTE_READONLY;
                    int cleared = SetBasic(readOnly, 0, 0, writable == 0 ? Native.FILE_ATTRIBUTE_NORMAL : writable);
                    if (cleared != 0) return cleared;
                }
                int status = Create(IntPtr.Zero, name, access | DELETE | (flush ? FILE_WRITE_DATA : 0),
                    Native.FILE_SHARE_READ, FILE_OPEN, options, 0, 0, out file);
                if (status != 0) return status;
                if (WindowsCopyId(file) != expected || !Query(file, out var actual))
                {
                    Close(ref file);
                    return STATUS_OBJECT_NAME_COLLISION;
                }
                if (readOnly == IntPtr.Zero) attributes = actual.Attributes;
                return 0;
            }
            finally
            {
                if (readOnly != IntPtr.Zero)
                {
                    if (file == IntPtr.Zero && attributes != 0) SetBasic(readOnly, 0, 0, attributes);
                    Close(ref readOnly);
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetCompressedFileSizeW(string path, out uint high);

        // Only for files already carried by Windows. Use the storage savings as a hint
        // without reading the input twice. The server negotiates compression in transit.
        internal static bool RequestCompression(string path, uint attributes, long size)
        {
            const uint candidates = Native.FILE_ATTRIBUTE_COMPRESSED | Native.FILE_ATTRIBUTE_SPARSE_FILE;
            if (size < LargeFrom || (attributes & candidates) == 0 || (attributes & (OwnWay & ~candidates)) != 0) return false;
            uint low = GetCompressedFileSizeW(path, out uint high);
            return low != uint.MaxValue && ((ulong)high << 32 | low) <= (ulong)(size - size / 4);
        }

        /// <summary>
        /// A file stored in a way of its own - a link, encrypted, compressed, sparse, in the cloud, with extended
        /// attributes, or going into a folder that compresses or encrypts - is copied by Windows itself, which knows
        /// how each is kept, and then compared with its original, data and what is stored beside it.  Rare, so it
        /// may take a little longer a file.
        /// </summary>
        void CopySpecial(Worker w, int d, CopyPlan.Part part, int i,
            IntPtr sourceFolder = default, IntPtr targetFolder = default)
        {
            string name = part.Name(i);
            string final = NameThere(part, i) ?? name;
            string from = Organize.Organizer.Long(CopyPlan.Join(_plan.From[d], name));
            string to = Organize.Organizer.Long(CopyPlan.Join(_plan.To[d], final)), write = to;
            long size = part.Size[i], before = w.Bytes;
            bool replace = false;
            var clash = ClashFor(part, i);
            if ((NeedsApproval(part, i) && clash != CopyClash.KeepBoth) || GetFileAttributesW(to) != uint.MaxValue)
            {
                if (clash == CopyClash.Skip) { part.Result[i] = CopyPlan.Skipped; w.Skipped++; w.Bytes += size; return; }
                if (clash != CopyClash.KeepBoth)
                {
                    write = Organize.Organizer.Long(CopyPlan.Join(_plan.To[d], TempName()));
                    replace = true;
                }
                else
                {
                    foreach (string next in Numbered(d, final))
                    {
                        write = Organize.Organizer.Long(CopyPlan.Join(_plan.To[d], next));
                        if (GetFileAttributesW(write) == uint.MaxValue)
                        {
                            RememberNumber(d, i, next);
                            break;
                        }
                    }
                }
            }

            const uint FailIfExists = 1, ProgressContinue = 0, ProgressCancel = 1;
            bool link = (part.Flags[i] & CopyPlan.FileLink) != 0;
            w.Before = before;
            string why = null;
            bool ownFolders = sourceFolder == IntPtr.Zero;
            string leaf = Path.GetFileName(write);
            long originalId = 0, writtenId = 0;
            (ulong, ulong, ulong)? copied = null;
            CopyProgressRoutine progress = (total, done, streamSize, streamDone, stream, reason, s, t, data) =>
            {
                const uint StreamSwitch = 1;
                if (reason == StreamSwitch && stream == 1)
                {
                    copied = WindowsCopyId(t);
                    if (!MatchesName(sourceFolder, name, WindowsCopyId(s), link) || !MatchesName(targetFolder, leaf, copied))
                    {
                        why = Message(FolderChanged);
                        return ProgressCancel;
                    }
                    if (_o.Move)
                    {
                        originalId = Native.FileIdOf(s);
                        writtenId = Native.FileIdOf(t);
                    }
                }
                w.Bytes = before + Math.Min(done, size);
#if TESTS
                WindowsProgressForTests?.Invoke(done);
#endif
                _o.Pause?.Wait(_ct);
                return TakenOff(w) || _ct.IsCancellationRequested ? ProgressCancel : ProgressContinue;
            };
            int cancel = 0;
            IntPtr pending = IntPtr.Zero;
            uint attributes = 0;
            try
            {
                if (link && _o.Move)
                {
                    why = "A file link cannot be moved between drives. Its target was not copied.";
                    return;
                }
                int status;
                if (ownFolders)
                {
                    status = OpenCheckedFolder(_plan.From[d], _plan.SourceFolderIds?[d], out sourceFolder);
                    if (status == 0) status = OpenCheckedFolder(_plan.To[d], _targetFolderIds[d], out targetFolder);
                    if (status != 0) { why = Message(status); return; }
                }
                using var source = new Organize.OrganizeRun.CopySource();
                source.Open(from, CheckStreams(d));
                if (NeedsApproval(part, i) &&
                    (!Query(source.Handle, out var actual) || !SourceMatches(d, i, source.Handle, actual)))
                {
                    why = SourceChanged;
                    return;
                }
                const uint RequestCompressedTraffic = 0x10000000;
                uint flags = FailIfExists;
                if (_localUpload && RequestCompression(from, part.Attributes[i], size)) flags |= RequestCompressedTraffic;
                if (!CopyFileExW(from, write, progress, ref cancel, flags))
                {
                    int error = Marshal.GetLastWin32Error();
                    // A failed create does not establish ownership of the destination. CopyFileEx
                    // removes its partial file on PROGRESS_CANCEL.
                    if (w.Off || _ct.IsCancellationRequested) { why = Stopped; return; }
                    why ??= "This file could not be copied: " + new Win32Exception(error).Message;
                    return;
                }
#if TESTS
                AfterWindowsCopyForTests?.Invoke(write);
#endif
                status = HoldWindowsCopy(write, copied, _o.Move, out pending, out attributes);
                // A scanner can briefly deny delete access after CopyFileEx closes the file.
                // Recheck the identity on every retry. Never delete a path we could not hold.
                for (int delay = 10; status == STATUS_SHARING_VIOLATION && delay <= 160; delay *= 2)
                {
                    System.Threading.Thread.Sleep(delay);
                    status = HoldWindowsCopy(write, copied, _o.Move, out pending, out attributes);
                }
                if (status != 0) { why = "The new file could not be checked or protected from changes: " + Message(status) + "\n" + write; return; }
                // Windows handled this transfer without our continuous handle protection.
                // Keep the comparison for moves even when ordinary read-back is off.
                bool verify = _verify || _o.Move;
                if (verify)
                {
                    if (!Organize.OrganizeRun.SameContents(from, write, _ct, false, true, out string lost))
                    {
                        why = lost != null ? "The destination drive does not support the extra data stored with this file (" + StreamName(lost) + ")." : NotTheSame;
                        return;
                    }
                }
                bool restore = _o.Move && (attributes & Native.FILE_ATTRIBUTE_READONLY) != 0;
                if (SetBasic(pending, part.Created[i], part.Modified[i], restore ? attributes & Settable : 0) != 0)
                {
                    if (restore) { why = "The copy could not be made read-only."; return; }
                    w.DatesLeft++;
                }
                if (_o.Move && (why = Flush(pending, dataOnly: false)) != null) return;
                if (TakenOff(w) || _ct.IsCancellationRequested) { why = Stopped; return; }
                if (replace)
                {
                    long modified = File.GetLastWriteTimeUtc(from).ToFileTimeUtc();
                    status = Publish(d, pending, targetFolder, final, modified, clash, out bool skip, i);
                    if (skip) { part.Result[i] = CopyPlan.Skipped; w.Skipped++; return; }
                    if (status != 0) { why = "The existing file could not be replaced: " + Message(status); return; }
                }
                if (link)
                {
                    w.LinksCopied++;
                    if (Query(source.Handle, out var linked))
                    {
                        part.Size[i] = linked.Size;
                        part.Modified[i] = linked.Modified;
                    }
                }
                if (_o.Move) RememberIds(d, i, originalId, writtenId);
                part.Result[i] = CopyPlan.Copied;
                w.Files++;
                // A file link's directory entry can be empty even when its target is not.
                if (verify) w.Checked += part.Size[i];
                w.Written += part.Size[i];
                w.Bytes = before + size;
                why = "";
            }
            catch (OperationCanceledException) { why = Stopped; }
            catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException) { why = ex.Message; }
            finally
            {
                if (why != "" && CutShort) why = Stopped;
                if (why != "" && pending != IntPtr.Zero) Unlink(pending, attributes);
                Close(ref pending);
                if (ownFolders) { Close(ref sourceFolder); Close(ref targetFolder); }
                w.Before = -1;
                if (why != "")
                {
                    w.Bytes = w.Off ? before : why == Stopped ? Math.Min(w.Bytes, before + size) : before + size;   // (as a large file's)
                    if (w.Off) { Drop(w, part, i); w.Off = false; }
                    else if (why != Stopped && part.Result[i] != CopyPlan.Skipped) Fail(w, d, part, i, why ?? "This item was not copied.");
                }
            }
        }
    }
}
