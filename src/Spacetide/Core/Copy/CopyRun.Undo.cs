using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Spacetide.Core.Organize;
using static Spacetide.Core.Copy.CopyNative;

namespace Spacetide.Core.Copy
{
    internal sealed unsafe partial class CopyRun
    {
        // Capture identity on the very handle that was renamed or verified. Looking
        // the name up afterwards could make Undo claim another program's file.
        readonly struct MoveStamp
        {
            internal readonly long Id, Size, Created, Modified, Changed;
            internal MoveStamp(IntPtr file, in OpenInfo info)
            {
                Id = (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) == 0 ? Native.FileIdOf(file) : 0;
                Size = info.Size;
                Created = info.Created;
                Modified = info.Modified;
                Changed = info.Changed;
            }
            internal MoveStamp(long id, in OpenInfo info)
            {
                Id = (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) == 0 ? id : 0;
                Size = info.Size;
                Created = info.Created;
                Modified = info.Modified;
                Changed = info.Changed;
            }
        }

        MoveStamp[][] _undo;
        MoveStamp[] _wholeUndo;
        Scanning.UsnJournal.Position _beforeFolders;
        Dictionary<string, VolumeInfo> _undoVolumes;
        uint _targetSerial;
        string _targetRoot;
        System.Threading.Tasks.Task _undoTask;
        bool _undoHeld;     // nothing may be written now (AppData.HoldWrites)

        void PrepareUndo(Dictionary<string, VolumeInfo> volumes, VolumeInfo target)
        {
            if (!target.IsNtfs || target.Serial == 0 || target.Kind != DriveKind.Fixed || target.Root.Length != 3) return;
            if (_undoHeld = AppData.WritesHeld) return;
            _undoVolumes = volumes;
            _targetSerial = target.Serial;
            _targetRoot = target.Root;
            _undo = new MoveStamp[_plan.Parts.Length][];
            for (int p = 0; p < _undo.Length; p++) _undo[p] = new MoveStamp[_plan.Parts[p].Count];
            // (moved whole, the folder behind a "subst" letter is gone before the record is written)
            for (int d = 0; d < _plan.Folders; d++)
                if (_plan.From[d].Length <= 3) RealFolder(_plan.From[d]);
        }

        // Undo puts back only where the drive itself has the item. A folder reached through a link or a "subst"
        // letter is therefore written as the drive has it. Each folder picked from is asked once.
        readonly Dictionary<string, string> _places = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string RealFolder(string path)
        {
            if (!_places.TryGetValue(path, out string real)) _places[path] = real = Safety.RealPath(path) ?? path;
            return real;
        }

        // The drive an item came from: a link can lead to another one than the letter it was picked under.
        VolumeInfo Origin(string real, string picked) =>
            _undoVolumes.TryGetValue(Path.GetPathRoot(real), out var volume) || _undoVolumes.TryGetValue(Path.GetPathRoot(picked), out volume) ? volume : null;

        static bool SafeField(string path) => path.IndexOf('\t') < 0 && path.IndexOf('\r') < 0 && path.IndexOf('\n') < 0;

        // Publish one complete journal. Failed moves, retained originals and
        // replacements cannot be undone. A history error must never fail a move, and is said beside it.
        void SaveUndo(CopyResult result, long knownMoved = -1)
        {
            long moved = knownMoved >= 0 ? knownMoved : result.Moved + result.Removed + result.FoldersMoved;
            if (moved == 0) return;
            if (AppData.WritesHeld) { result.UndoNotSaved = true; return; }
            string temp = null;
            try
            {
                string file = OrganizeRun.NewLogFile(DateTime.Now);
                Directory.CreateDirectory(OrganizeRun.LogFolder);
                int count = 0;
                // Buffer file writes separately. The encoder reserves up to 18 bytes
                // per character for unusual Windows names, even for a single folder.
                string pending = file + ".tmp";
                int buffer = moved <= 8 ? 4096 : 32768;
                using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer))
                {
                    temp = pending;
                    using var log = new StreamWriter(stream, UndoLog.Utf8, moved <= 8 ? 1024 : moved <= 128 ? 4096 : 8192);
                    char[] num = new char[24];
                    void WriteUnsigned(ulong value)
                    {
                        int at = num.Length;
                        do { num[--at] = (char)('0' + (int)(value % 10)); value /= 10; } while (value != 0);
                        log.Write(num, at, num.Length - at);
                    }
                    void WriteLong(long value)
                    {
                        if (value < 0) { log.Write('-'); WriteUnsigned(unchecked((ulong)-value)); }
                        else WriteUnsigned((ulong)value);
                    }
                    string folder = FileTree.NameIn(_plan.Target.TrimEnd('\\'));   // (none for a drive itself)
                    log.WriteLine("# " + OrganizeRun.MovedTo + (folder.Length > 0 ? folder : _plan.Target).Replace('\n', ' ').Replace('\r', ' '));
                    void Record(string from, string to, in MoveStamp stamp, uint original, string kind,
                        CopyPlan.Part part = null, int index = 0, string final = null)
                    {
                        if (stamp.Id == 0 || stamp.Created <= 0 || stamp.Modified <= 0 || stamp.Changed <= 0) return;
                        // Write straight from the plan's name buffer. Only a renamed
                        // destination needs a separate leaf. Validate before writing.
                        int at = 0, length = 0;
                        if (part != null)
                        {
                            at = part.NameAt[index];
                            length = part.NameLength[index];
                            for (int j = at; j < at + length; j++)
                                if (part.Names[j] is '\t' or '\r' or '\n') return;
                            if (final != null && !SafeField(final)) return;
                        }
                        log.Write("transfer\t"); log.Write(from);
                        if (part != null) log.Write(part.Names, at, length);
                        log.Write('\t'); log.Write(to);
                        if (final != null) log.Write(final);
                        else if (part != null) log.Write(part.Names, at, length);
                        log.Write('\t'); WriteLong(stamp.Size); log.Write('\t'); WriteLong(stamp.Modified);
                        log.Write('\t'); WriteLong(stamp.Created); log.Write('\t'); WriteLong(stamp.Id);
                        log.Write('\t'); WriteLong(stamp.Changed); log.Write('\t'); WriteUnsigned(original);
                        log.Write('\t'); WriteUnsigned(_targetSerial); log.Write('\t'); log.Write(kind);
                        if (kind == "directory" && _beforeFolders.IsValid && _beforeFolders.Usn > 0)
                        {
                            log.Write('\t'); WriteUnsigned(_beforeFolders.JournalId);
                            log.Write('\t'); WriteLong(_beforeFolders.Usn);
                        }
                        log.WriteLine();
                        count++;
                    }
                    string RealFrom(string picked, bool loose)
                    {
                        string parent = Path.GetDirectoryName(picked);
                        return loose || string.IsNullOrEmpty(parent) ? RealFolder(picked) : CopyPlan.Join(RealFolder(parent), FileTree.NameIn(picked));
                    }
                    string realTarget = RealFolder(_plan.Target), realRoot = null;
                    int root = -1;
                    for (int d = 0; d < _plan.Folders; d++)
                    {
                        if (root != _plan.Root[d])
                            realRoot = RealFrom(_plan.From[root = _plan.Root[d]], (_plan.FolderFlags[root] & CopyPlan.FolderLoose) != 0);
                        string rest = _plan.From[d].Substring(_plan.From[root].Length).TrimStart('\\');   // (a drive's root ends in the slash)
                        string from = rest.Length == 0 ? realRoot : CopyPlan.Join(realRoot, rest), to = _plan.To[d].Substring(_plan.Target.Length).TrimStart('\\');
                        to = to.Length == 0 ? realTarget : CopyPlan.Join(realTarget, to);
                        if (!SafeField(from) || !SafeField(to) || Origin(from, _plan.From[d]) is not VolumeInfo source ||
                            source.Kind != DriveKind.Fixed || !source.IsNtfs || source.Serial == 0) continue;
                        if ((_plan.FolderFlags[d] & CopyPlan.FolderWhole) != 0)
                        {
                            if (_wholeUndo != null) Record(from, to, _wholeUndo[d], source.Serial, "directory");
                            continue;
                        }
                        // A folder this run made there goes when it is empty again, and gives the one it was its looks and dates back.
                        if (_dated[d] && _targetFolderIds[d] is (_, ulong id, _))
                        {
                            log.Write("folder\t"); log.Write(to); log.Write('\t'); WriteUnsigned(_targetSerial);
                            log.Write('\t'); WriteLong(unchecked((long)id)); log.Write('\t'); WriteLong(_plan.FolderCreated[d]);
                            log.Write('\t'); log.Write(from); log.Write('\t'); WriteUnsigned(source.Serial);
                            log.Write('\t'); WriteUnsigned(_plan.FolderAttributes[d] & Settable);
                            log.Write('\t'); WriteLong(_plan.FolderModified[d]); log.WriteLine();
                        }
                        int p = _plan.PartOf[d];
                        if (_plan.Count[d] == 0) continue;
                        from = CopyPlan.Join(from, "");
                        to = CopyPlan.Join(to, "");
                        var part = _plan.Parts[p];
                        string kind = (_plan.FolderFlags[d] & CopyPlan.FolderSame) != 0 ? "file" : "copy";
                        for (int i = _plan.First[d], end = i + _plan.Count[d]; i < end; i++)
                        {
                            if (part.Result[i] != CopyPlan.Moved ||
                                ((part.Flags[i] & (CopyPlan.There | CopyPlan.Mine)) == CopyPlan.There && ClashFor(part, i) != CopyClash.KeepBoth)) continue;
                            Record(from, to, _undo[p][i], source.Serial, kind, part, i, _plan.NameThere(_plan.PartOf[d], i));
                        }
                    }
                }
                if (count == 0) return;
                if (AppData.WritesHeld) { result.UndoNotSaved = true; return; }
                File.Move(temp, file);
                temp = null;
                result.UndoKey = Path.GetFileNameWithoutExtension(file);
                OrganizeRun.TrimHistory();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException) { result.UndoNotSaved = true; }
            finally
            {
                if (temp != null) try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}
