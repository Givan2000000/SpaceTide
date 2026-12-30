using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Organize
{
    public static partial class OrganizeRun
    {
        internal const string NoItem = "this item no longer exists";

        // What the files of one folder have in common. Its handle stays open from file to file, so nobody can move or replace
        // the folder meanwhile, and which drive a folder is on is asked once: that takes longer than putting a file back.
        sealed class UndoPlaces : IDisposable
        {
            string _parent;
            uint _volume;
            SafeFileHandle _held;
            readonly string[] _folders = new string[2], _roots = new string[2];

            /// <summary>Whether the drive of a file is being searched for deleted files (asked each time; only its root is remembered).</summary>
            /// <param name="which">0: where the file goes, 1: where it is.</param>
            internal bool IsHeld(string file, int which)
            {
                string folder = Path.GetDirectoryName(file);
                if (_folders[which] != folder) (_folders[which], _roots[which]) = (folder, AppData.RootOf(folder));
                return AppData.IsHeldRoot(_roots[which]);
            }

            internal bool Pin(string parent, uint volume, HashSet<string> made)
            {
                if (_held != null && _parent == parent && _volume == volume) return true;
                Dispose();
                _held = RestoreParent(parent, volume, made);
                (_parent, _volume) = (parent, volume);
                return _held != null;
            }

            public void Dispose()
            {
                _held?.Dispose();
                _held = null;
            }
        }

        // Transfer journals have stricter identity requirements than legacy
        // rename records. Do not fall back to a size or path match.
        struct Transferred
        {
            internal string From, To;
            internal long Size, Modified, Created, Id, Changed;
            internal uint Origin, Target;
            internal bool Folder, Copied;
            internal Scanning.UsnJournal.Position Before;   // where the drive's journal was before the folder moved

            internal static bool Read(string[] fields, out Transferred item)
            {
                item = default;
                if (fields.Length != 11 && (fields.Length != 13 || fields[10] != "directory" ||
                        !ulong.TryParse(fields[11], out item.Before.JournalId) || !item.Before.IsValid ||
                        !long.TryParse(fields[12], out item.Before.Usn) || item.Before.Usn <= 0) ||
                    !long.TryParse(fields[3], out item.Size) || item.Size < 0 ||
                    !long.TryParse(fields[4], out item.Modified) || item.Modified <= 0 ||
                    !long.TryParse(fields[5], out item.Created) || item.Created <= 0 ||
                    !ReadNumber(fields[6], out item.Id) || item.Id == 0 ||
                    !long.TryParse(fields[7], out item.Changed) || item.Changed <= 0 ||
                    !uint.TryParse(fields[8], out item.Origin) || item.Origin == 0 ||
                    !uint.TryParse(fields[9], out item.Target) || item.Target == 0 ||
                    fields[10] != "directory" && fields[10] != "file" && fields[10] != "copy") return false;
                (item.From, item.To, item.Folder, item.Copied) = (fields[1], fields[2], fields[10] == "directory", fields[10] == "copy");
                return true;
            }

            /// <summary>Whether this is the item, as the move left it or as Undo of a later run brought it back there.</summary>
            internal bool Is(SafeFileHandle handle, Organizer.BY_HANDLE_FILE_INFORMATION info, PutBackSince since)
            {
                // (a folder with an icon of its own and its desktop.ini are system items, and were moved all the same)
                const uint excluded = Native.FILE_ATTRIBUTE_REPARSE_POINT | Native.FILE_ATTRIBUTE_OFFLINE |
                    Native.FILE_ATTRIBUTE_RECALL_ON_OPEN | Native.FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS;
                long id = ((long)info.IndexHigh << 32) | info.IndexLow;
                return (info.Attributes & excluded) == 0 && Folder == ((info.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) &&
                    info.VolumeSerialNumber == Target && (info.CreationTime == Created || Folder && since.MadeAgain(To, id)) &&
                    (Folder || info.LastWriteTime == Modified && info.Links == 1 && (((long)info.SizeHigh << 32) | info.SizeLow) == Size) &&
                    Copy.CopyNative.Query(handle.DangerousGetHandle(), out var now) &&
                    string.Equals(Native.FinalPath(handle), Organizer.Long(To), StringComparison.OrdinalIgnoreCase) &&
                    (id == Id && info.LastWriteTime == Modified && now.Changed == Changed ||
                     (Folder ? (id == Id || since.MadeAgain(To, id)) && (info.LastWriteTime == Modified || since.Touched(To, info.LastWriteTime)) && since.Touched(To, now.Changed)
                             : since.Is(To, id, Size, Modified, Created, now.Changed)));
            }
        }

        static string UndoTransfer(string[] fields, Progress progress, CopyStaging staging, UndoPlaces places, HashSet<string> made,
            UndoNotes notes, PutBackSince since, byte[] restored, int index, CancellationToken ct, out string retained)
        {
            retained = null;
            if (!Transferred.Read(fields, out var was)) return "A transfer record is incomplete. No item was moved for this entry.";
            string from = was.From, to = was.To;
            progress.Current = to;
            bool directory = was.Folder;
            // (a folder, moved whole or gone from where it was, is not held open meanwhile)
            if (directory) places.Dispose();
            bool ValidPath(string path, int which) => path.Length > 3 && path[1] == ':' && path[2] == '\\' &&
                path.IndexOf(':', 2) < 0 && Copy.CopyPlan.Full(path) == path && !(directory ? AppData.IsHeld(path) : places.IsHeld(path, which)) &&
                (directory ? Safety.CannotRenameFolder(path) : Safety.CannotRenameFile(path)) == null;
            if (!ValidPath(from, 0) || !ValidPath(to, 1) || string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
                return to + ": the original location or the current location is unavailable or protected.";

            if (File.Exists(Organizer.Long(from)) || Directory.Exists(Organizer.Long(from)))
                return !was.Copied && AlreadyBack(from, to, was.Size, was.Modified, was.Created, was.Id, directory, restored, index, progress)
                    ? null : from + ": its old name is now taken.";
            // Keep the original folder pinned during publication. A mounted
            // volume or a redirected parent must not receive a restored file.
            string parent = Path.GetDirectoryName(from);
            ct.ThrowIfCancellationRequested();
            if (was.Copied)
            {
                // (its number is compared with the rest of it)
                var step = new Step { From = new Source { Path = to, Size = was.Size, Created = was.Created, Modified = was.Modified },
                    To = from, CrossDrive = true };
                SafeFileHandle originalFolder = null;
                try
                {
                    string kept = CopyBack(step, progress, staging, notes, index, string.Join("\t", fields), ct, out string error, (handle, info) =>
                        was.Is(handle, info, since) && (originalFolder = RestoreParent(parent, was.Origin, made)) != null);
                    if (kept != null) retained = to + ": " + kept;
                    return error == null ? null : to + ": " + error;
                }
                finally { originalFolder?.Dispose(); }
            }

            uint flags = Native.FILE_FLAG_OPEN_REPARSE_POINT | (directory ? Native.FILE_FLAG_BACKUP_SEMANTICS : 0);
            using var item = Native.CreateFileW(Organizer.Long(to), DeleteAccess | Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ,
                IntPtr.Zero, Native.OPEN_EXISTING, flags, IntPtr.Zero);
            if (item.IsInvalid || !Organizer.GetFileInformationByHandle(item, out var info) || !was.Is(item, info, since))
                return to + ": missing, in use or changed since the move.";
            if (directory && (!TreeUnchanged(to, was.Changed, was.Before, ct, since) || !was.Is(item, info, since)))
                return to + ": the contents of this folder changed after the move.";
            if (!places.Pin(parent, was.Origin, made)) return from + ": the original drive or folder changed.";
            if (!Rename.RenameRun.RenameHandle(item, from)) return from + ": could not restore the original name.";
            long id = ((long)info.IndexHigh << 32) | info.IndexLow;
            if (id != was.Id) notes.Had(index, string.Join("\t", fields), id);
            else if (directory) since.Now(string.Join("\t", fields));
            return null;
        }

        // A whole-folder rename did not list its children. Check descendants
        // only on Undo so the initial move stays independent of tree size.
        internal static unsafe bool TreeUnchanged(string path, long moved, Scanning.UsnJournal.Position cutoff, CancellationToken ct, PutBackSince since = null)
        {
            // What Undo of a later run brought back in there is as it was.
            bool Explained(string child, SafeFileHandle handle, long changed)
            {
                if (since == null || !Organizer.GetFileInformationByHandle(handle, out var item)) return false;
                child = path + child.Substring(Organizer.Long(path).Length);
                if ((item.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) return since.Touched(child, changed);
                return since.Is(child, ((long)item.IndexHigh << 32) | item.IndexLow, ((long)item.SizeHigh << 32) | item.SizeLow, item.LastWriteTime, item.CreationTime, changed);
            }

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
                        info.Changed <= 0 || info.Changed > moved && !Explained(child, handle, info.Changed)) return false;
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
