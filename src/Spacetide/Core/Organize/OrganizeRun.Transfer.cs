using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Organize
{
    public static partial class OrganizeRun
    {
        // Transfer journals have stricter identity requirements than legacy
        // rename records. Do not fall back to a size or path match.
        static string UndoTransfer(string[] fields, Progress progress, CopyStaging staging, HashSet<string> made, CancellationToken ct, out string retained)
        {
            retained = null;
            var cutoff = new Scanning.UsnJournal.Position();
            if (fields.Length != 11 && (fields.Length != 13 || fields[10] != "directory" ||
                    !ulong.TryParse(fields[11], out cutoff.JournalId) || !cutoff.IsValid ||
                    !long.TryParse(fields[12], out cutoff.Usn) || cutoff.Usn <= 0) ||
                !long.TryParse(fields[3], out long size) || size < 0 ||
                !long.TryParse(fields[4], out long modified) || modified <= 0 ||
                !long.TryParse(fields[5], out long created) || created <= 0 ||
                !ReadNumber(fields[6], out long id) || id == 0 ||
                !long.TryParse(fields[7], out long changed) || changed <= 0 ||
                !uint.TryParse(fields[8], out uint origin) || origin == 0 ||
                !uint.TryParse(fields[9], out uint target) || target == 0 ||
                fields[10] != "directory" && fields[10] != "file" && fields[10] != "copy")
                return "A transfer record is incomplete. No item was moved for this entry.";

            string from = fields[1], to = fields[2];
            progress.Current = to;
            bool directory = fields[10] == "directory";
            bool ValidPath(string path) => path.Length > 3 && path[1] == ':' && path[2] == '\\' &&
                path.IndexOf(':', 2) < 0 && Copy.CopyPlan.Full(path) == path && !AppData.IsHeld(path) &&
                (directory ? Safety.CannotRenameFolder(path) : Safety.CannotRenameFile(path)) == null;
            if (!ValidPath(from) || !ValidPath(to) || string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
                return to + ": the original location or the current location is unavailable or protected.";

            bool Matches(SafeFileHandle handle, Organizer.BY_HANDLE_FILE_INFORMATION info)
            {
                // (a folder with an icon of its own and its desktop.ini are system items, and were moved all the same)
                const uint excluded = Native.FILE_ATTRIBUTE_REPARSE_POINT | Native.FILE_ATTRIBUTE_OFFLINE |
                    Native.FILE_ATTRIBUTE_RECALL_ON_OPEN | Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS;
                return (info.Attributes & excluded) == 0 && directory == ((info.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) &&
                    info.VolumeSerialNumber == target && ((long)info.IndexHigh << 32 | info.IndexLow) == id &&
                    info.CreationTime == created && info.LastWriteTime == modified &&
                    (directory || info.Links == 1 && ((long)info.SizeHigh << 32 | info.SizeLow) == size) &&
                    Copy.CopyNative.Query(handle.DangerousGetHandle(), out var now) && now.Changed == changed &&
                    string.Equals(Native.FinalPath(handle), Organizer.Long(to), StringComparison.OrdinalIgnoreCase);
            }

            if (File.Exists(Organizer.Long(from)) || Directory.Exists(Organizer.Long(from)))
                return from + ": something has its old name now.";
            // Keep the original folder pinned during publication. A mounted
            // volume or a redirected parent must not receive a restored file.
            string parent = Path.GetDirectoryName(from);
            ct.ThrowIfCancellationRequested();
            if (fields[10] == "copy")
            {
                var step = new Step { From = new Source { Path = to, Size = size, FileId = id, Created = created, Modified = modified },
                    To = from, CrossDrive = true };
                SafeFileHandle originalFolder = null;
                try
                {
                    string kept = CopyAcross(step, progress, staging, ct, null, null, out string error, (handle, info) =>
                        Matches(handle, info) && (originalFolder = RestoreParent(parent, origin, made)) != null);
                    if (kept != null) retained = to + ": " + kept;
                    return error == null ? null : to + ": " + error;
                }
                finally { originalFolder?.Dispose(); }
            }

            uint flags = Native.FILE_FLAG_OPEN_REPARSE_POINT | (directory ? Native.FILE_FLAG_BACKUP_SEMANTICS : 0);
            using var item = Native.CreateFileW(Organizer.Long(to), DeleteAccess | Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ,
                IntPtr.Zero, Native.OPEN_EXISTING, flags, IntPtr.Zero);
            if (item.IsInvalid || !Organizer.GetFileInformationByHandle(item, out var info) || !Matches(item, info))
                return to + ": missing, in use or changed since the move.";
            if (directory && (!TreeUnchanged(to, changed, cutoff, ct) || !Matches(item, info)))
                return to + ": something inside this folder changed after the move.";
            using var held = RestoreParent(parent, origin, made);
            if (held == null) return from + ": the original drive or folder changed.";
            return Rename.RenameRun.RenameHandle(item, from) ? null : from + ": could not restore the original name.";
        }

        // A whole-folder rename did not list its children. Check descendants
        // only on Undo so the initial move stays independent of tree size.
        internal static unsafe bool TreeUnchanged(string path, long moved, Scanning.UsnJournal.Position cutoff, CancellationToken ct)
        {
            uint* tag = stackalloc uint[2];   // FILE_ATTRIBUTE_TAG_INFORMATION
            bool checkedJournal = false;
            var pending = new Stack<string>();
            pending.Push(Organizer.Long(path));
            while (pending.Count != 0)
                foreach (string child in Directory.EnumerateFileSystemEntries(pending.Pop()))
                {
                    ct.ThrowIfCancellationRequested();
                    using var handle = Native.CreateFileW(child, Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ,
                        IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
                    if (handle.IsInvalid || !Copy.CopyNative.Query(handle.DangerousGetHandle(), out var info) ||
                        info.Changed <= 0 || info.Changed > moved) return false;
                    // A link in the folder went with it as it is, and goes back so. What it leads to is not in the folder.
                    bool link = (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0;
                    if (link && (Native.NtQueryInformationFile(handle.DangerousGetHandle(), out _, tag, 8, 35 /* FileAttributeTagInformation */) != 0 ||
                        (tag[1] & Native.IO_REPARSE_TAG_NAME_SURROGATE_BIT) == 0)) return false;
                    // Equal timestamps alone cannot tell which change came first.
                    // Older logs have no cutoff, so leave an ambiguous tree in place.
                    if (info.Changed == moved)
                    {
                        if (!checkedJournal)
                        {
                            if (!cutoff.IsValid) return false;
                            var current = Scanning.UsnJournal.Query(Path.GetPathRoot(path));
                            if (current.JournalId != cutoff.JournalId || current.FirstUsn > cutoff.Usn ||
                                current.Usn < cutoff.Usn) return false;
                            checkedJournal = true;
                        }
                        long usn = Native.FileUsn(handle, (ulong)Native.FileIdOf(handle.DangerousGetHandle()));
                        if (usn == 0 || usn >= cutoff.Usn) return false;
                    }
                    if (!link && (info.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) pending.Push(child);
                }
            return true;
        }

        /// <summary>Opens a folder, made again with those above it where it is gone; null when it is not on that drive any more.</summary>
        static SafeFileHandle RestoreParent(string path, uint volume, HashSet<string> made)
        {
            var missing = new Stack<string>();
            while (!Directory.Exists(Organizer.Long(path)))
            {
                missing.Push(path);
                path = Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(path)) return null;
            }
            var held = OpenParent(Organizer.Long(path), volume);
            while (held != null && missing.Count > 0)
            {
                string folder = missing.Pop(), name = Organizer.Long(folder);
                using (var parent = held)
                {
                    if (!CreateDirectoryW(name, IntPtr.Zero)) return null;
                    made.Add(folder);
                    held = OpenParent(name, volume);
                }
            }
            return held;
        }

        static SafeFileHandle OpenParent(string name, uint volume)
        {
            var folder = Native.CreateFileW(name, Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            if (!folder.IsInvalid && Organizer.GetFileInformationByHandle(folder, out var info) &&
                info.VolumeSerialNumber == volume && (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) == 0 &&
                string.Equals(Native.FinalPath(folder), name, StringComparison.OrdinalIgnoreCase)) return folder;
            folder.Dispose();
            return null;
        }
    }
}
