using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace Spacetide.Core.Organize
{
    public static partial class OrganizeRun
    {
        internal static volatile int HistoryLimit;   // 0 keeps every run
        static readonly object RetentionLock = new object();

        public enum RunKind { Unknown, Rename, Move }

        enum Pending : byte { None, File, Folder }

        public sealed class Run
        {
            public string File = "", Title = "";
            public RunKind Kind;
            public DateTime When;
            public int Files, Folders, Restored;
            internal int RemainingFolders;
            public bool Undone, Unavailable;
            /// <summary>It was stopped before it was through; how many items it was asked for and did not do.</summary>
            internal bool Stopped;
            internal int Left;
            /// <summary>The first item, where it was and where it went, and the folders that held all of them before and after.</summary>
            internal string From, To, Folder, ToFolder;
            internal long Bytes;
            internal TimeSpan? Took;
        }

        /// <summary>How the record of a move by Copy / Move or by Paste is named, before the folder.  It is in English,
        /// because the language may be another one by the time it is read.</summary>
        internal const string MovedTo = "Moved items to ";

        static bool IsUndoRecord(string line) => line.StartsWith("move\t", StringComparison.Ordinal) ||
            line.StartsWith("copy\t", StringComparison.Ordinal) || line.StartsWith("kept\t", StringComparison.Ordinal) ||
            line.StartsWith("transfer\t", StringComparison.Ordinal);

        /// <summary>The item of this line is a folder: a rename says it last, a move by Copy / Move has a number after it.</summary>
        internal static bool IsFolder(string line) => line.StartsWith("transfer\t", StringComparison.Ordinal)
            ? line.IndexOf(Rename.RenameRun.DirectoryMarker, StringComparison.Ordinal) > 0   // (no path begins with that word)
            : line.EndsWith(Rename.RenameRun.DirectoryMarker, StringComparison.Ordinal);

        /// <summary>List filenames once. Only the logs on the selected page need to be opened.</summary>
        internal static List<string> HistoryFiles()
        {
            var files = new List<string>();
            // (the copy's own listing, which the paste helper has already: Directory's enumerators would be 18 KB more there)
            var names = Copy.CopyPlan.FileNames(Path.GetFullPath(LogFolder));
            if (names == null && Directory.Exists(LogFolder)) throw new UnauthorizedAccessException();
            if (names != null)
                foreach (string name in names)
                    if (name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".undone", StringComparison.OrdinalIgnoreCase))
                        files.Add(Path.Combine(LogFolder, name));
            files.Sort(StringComparer.Ordinal);
            files.Reverse();
            return files;
        }

        /// <summary>When a run was made, from its file's name, without opening it; for a log from before the names had
        /// the time, when the file was made.</summary>
        internal static DateTime HistoryTime(string file)
        {
            string name = Path.GetFileNameWithoutExtension(file);
            if (name.Length >= 23 && DateTime.TryParseExact(name.Substring(0, 23), "yyyyMMdd-HHmmss-fffffff",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var when)) return when;
            try { return File.GetCreationTime(file); }
            catch (IOException) { return default; }
            catch (UnauthorizedAccessException) { return default; }
        }

        /// <summary>
        /// How long the run of this log took, as the action log says it too: from its name to its last line, and without the
        /// time it was held. Null where that cannot be told.
        /// </summary>
        internal static TimeSpan? TimeOf(string file, TimeSpan held)
        {
            if (file == null) return null;
            try
            {
                var ended = File.GetLastWriteTime(file) - held;
                var took = ended - HistoryTime(file);
                if (took < TimeSpan.Zero) return null;
                if (held > TimeSpan.Zero) File.SetLastWriteTime(file, ended);
                return took;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

#if TESTS
        // The filename contains the time, but only the first lines tell a rename from a move. Filtering never needs to
        // read the item records.
        internal static RunKind HistoryKind(string file)
        {
            try
            {
                using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(input);
                string title = ReadTitle(reader);
                return title == null ? RunKind.Unknown : KindOf(title, reader.ReadLine());
            }
            catch (IOException) { return RunKind.Unknown; }
            catch (UnauthorizedAccessException) { return RunKind.Unknown; }
        }
#endif

        /// <summary>
        /// A run's kind, from the line under its title.  A journal from before that line was written has its first item
        /// there: its title tells when it is in English, and otherwise the item does, by whether it left its folder.
        /// </summary>
        static RunKind KindOf(string title, string second)
        {
            if (second == UndoLog.Renames || title.StartsWith("Renamed ", StringComparison.Ordinal)) return RunKind.Rename;
            if (second == UndoLog.Moves || title.StartsWith("Moved ", StringComparison.Ordinal) || title.StartsWith("Sorted ", StringComparison.Ordinal))
                return RunKind.Move;
            if (second == null) return RunKind.Unknown;
            if (second.StartsWith("folder\t", StringComparison.Ordinal)) return RunKind.Move;   // only a move makes folders
            if (!IsUndoRecord(second)) return RunKind.Unknown;
            var parts = second.Split(JournalSeparator, 4);
            if (parts.Length < 4 || !(parts[1].StartsWith(@"\\", StringComparison.Ordinal) || parts[1].IndexOf(@":\", StringComparison.Ordinal) == 1)) return RunKind.Unknown;
            int from = parts[1].LastIndexOf('\\'), to = parts[2].LastIndexOf('\\');
            return parts[0] == "move" && from == to && string.Compare(parts[1], 0, parts[2], 0, from, StringComparison.OrdinalIgnoreCase) == 0
                ? RunKind.Rename : RunKind.Move;
        }

        static string ReadTitle(StreamReader reader)
        {
            string line = reader.ReadLine();
            return line != null && line.StartsWith("# ", StringComparison.Ordinal) ? line.Substring(2) : null;
        }

        /// <summary>Where taking runs back works: in the folders whose items were renamed, and at both ends of what was moved or copied.</summary>
        internal static WorkPlaces Places(params string[] files)
        {
            var places = new WorkPlaces();
            foreach (string file in files) AddPlaces(places, file);
            return places;
        }

        static void AddPlaces(WorkPlaces places, string file)
        {
            using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            string before = "";
            for (string line; (line = reader.ReadLine()) != null;)
            {
                bool item = IsUndoRecord(line);
                if (!item && !line.StartsWith("folder\t", StringComparison.Ordinal)) continue;
                int from = line.IndexOf('\t') + 1, end = line.IndexOf('\t', from);
                if (end < 0) end = line.Length;
                if (item && end < line.Length)
                {
                    int cut = line.LastIndexOf('\\', end - 1), next = line.IndexOf('\t', end + 1);
                    string to = line.Substring(end + 1, (next < 0 ? line.Length : next) - end - 1);
                    if (cut > from && to.LastIndexOf('\\') == cut - from && string.CompareOrdinal(line, from, to, 0, cut - from) == 0)
                    {
                        // (one after the other in the same folder: hundreds of thousands of them)
                        if (before.Length == cut - from && string.CompareOrdinal(line, from, before, 0, before.Length) == 0) continue;
                        before = line.Substring(from, cut - from);
                        places.Writes(before, through: true);
                        continue;
                    }
                    places.Writes(to);
                }
                places.Writes(line.Substring(from, end - from));
            }
        }

        internal static Run ReadHistoryRun(string file, CancellationToken ct = default)
        {
            var run = new Run { File = file, Title = Path.GetFileNameWithoutExtension(file) };
            run.Undone = file.EndsWith(".undone", StringComparison.OrdinalIgnoreCase);
            bool dated = run.Title.Length >= 23 && DateTime.TryParseExact(run.Title.Substring(0, 23),
                "yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture, DateTimeStyles.None, out run.When);
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (!dated) run.When = File.GetCreationTime(file);
                using var reader = new StreamReader(stream);
                string title = ReadTitle(reader);
                run.Title = title ?? run.Title;
                bool hasFoldersToClean = false;
                CommonFolder before = default, after = default;
                // Journal offsets include headers, folder cleanup and earlier retries.
                // Mark only actual items, and count each completed item once.
                var pending = run.Undone ? null : new List<Pending> { Pending.None };
                for (int i = 1; ; i++)
                {
                    if ((i & 255) == 1) ct.ThrowIfCancellationRequested();
                    string line = reader.ReadLine();
                    if (i == 1 && title != null) run.Kind = KindOf(title, line);
                    if (line == null) break;
                    bool item = IsUndoRecord(line);
                    bool folder = item && IsFolder(line);
                    pending?.Add(!item ? Pending.None : folder ? Pending.Folder : Pending.File);
                    if (item)
                    {
                        if (folder) { run.Folders++; run.RemainingFolders++; }
                        else run.Files++;
                        int from = line.IndexOf('\t') + 1, to = line.IndexOf('\t', from) + 1, size = to == 0 ? 0 : line.IndexOf('\t', to) + 1;
                        if (size == 0) continue;
                        before.Add(line, from, to - 1 - from);
                        after.Add(line, to, size - 1 - to);
                        run.From ??= line.Substring(from, to - 1 - from);
                        run.To ??= line.Substring(to, size - 1 - to);
                        int end = line.IndexOf('\t', size);
                        if (ReadNumber(line, size, end < 0 ? line.Length : end, out long bytes)) run.Bytes += bytes;
                    }
                    else if (line.StartsWith("folder\t", StringComparison.Ordinal)) hasFoldersToClean = true;
                    else if (line == UndoLog.Stopped) run.Stopped = true;
                    else if (line.StartsWith(UndoLog.Left, StringComparison.Ordinal)) int.TryParse(line.Substring(UndoLog.Left.Length), NumberStyles.None, CultureInfo.InvariantCulture, out run.Left);
                    else if (line.StartsWith(UndoLog.Took, StringComparison.Ordinal) && ReadNumber(line, UndoLog.Took.Length, line.Length, out long worked) &&
                        worked <= TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond) run.Took = TimeSpan.FromTicks(worked * TimeSpan.TicksPerMillisecond);
                    else if (pending != null && line.StartsWith("undid\t", StringComparison.Ordinal) &&
                        ReadNumber(line, 6, line.Length, out long at) && at > 0 && at < i && pending[(int)at] != Pending.None)
                    {
                        if (pending[(int)at] == Pending.Folder) run.RemainingFolders--;
                        pending[(int)at] = Pending.None;
                        run.Restored++;
                    }
                }
                run.Unavailable = run.Files + run.Folders == 0 && !hasFoldersToClean;
                run.Folder = before.Path;
                run.ToFolder = after.Path;
                // the last line was written as the last item was done; an Undo writes more, and a move by Copy / Move writes it all at its end
                var took = File.GetLastWriteTime(file) - run.When;
                if (dated && !run.Undone && run.Restored == 0 && took >= TimeSpan.Zero && took < TimeSpan.FromDays(2) &&
                    !run.Title.StartsWith(MovedTo, StringComparison.Ordinal)) run.Took ??= took;
            }
            catch (IOException) { run.Unavailable = true; }
            catch (UnauthorizedAccessException) { run.Unavailable = true; }
            return run;
        }

#if TESTS
        /// <summary>The runs kept, the latest first.</summary>
        public static List<Run> History(int max = 10)
        {
            var runs = new List<Run>();
            try
            {
                var files = HistoryFiles();
                for (int i = 0; i < Math.Min(max, files.Count); i++) runs.Add(ReadHistoryRun(files[i]));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return runs;
        }
#endif

        internal static bool TrimHistory()
        {
            if (HistoryLimit == 0) return true;
            lock (RetentionLock)
            {
                int keep = HistoryLimit;
                if (keep == 0) return true;
                if (AppData.WritesHeld) return false;
                bool complete = true;
                try
                {
                    var files = HistoryFiles();
                    files.RemoveAll(file => !IsManagedHistoryName(Path.GetFileNameWithoutExtension(file)));
                    for (int i = files.Count - 1; i >= keep; i--)
                    {
                        string file = files[i];
                        // An exclusive handle keeps Apply or Undo from opening the old journal while it is being removed.
                        using var log = Native.CreateFileW(Organizer.Long(file), DeleteAccess | Native.FILE_READ_ATTRIBUTES, 0,
                            IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
                        if (log.IsInvalid || !Organizer.GetFileInformationByHandle(log, out var info) ||
                            (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) != 0 ||
                            !ScannedDelete.Unlink(log, (FileAttributes)info.Attributes, out _)) complete = false;
                    }
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
                return complete;
            }
        }

        // yyyyMMdd-HHmmss-fffffff-, then a GUID's 32 letters: what NewLogFile names its files. (Read by hand: DateTime's own
        // reader is slow for a folder of them, and 33 KB more in the paste helper.)
        internal static bool IsManagedHistoryName(string name)
        {
            if (name.Length != 56 || name[8] != '-' || name[15] != '-' || name[23] != '-') return false;
            for (int i = 0; i < 56; i++)
            {
                char c = name[i];
                if (c <= '9' ? c < '0' && !(c == '-' && (i == 8 || i == 15 || i == 23)) : i < 24 || (uint)((c | 32) - 'a') > 5) return false;
            }
            int Number(int at, int digits)
            {
                int value = 0;
                for (int i = at; i < at + digits; i++) value = value * 10 + name[i] - '0';
                return value;
            }
            int year = Number(0, 4), month = Number(4, 2), day = Number(6, 2);
            return year > 0 && month >= 1 && month <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) &&
                Number(9, 2) < 24 && Number(11, 2) < 60 && Number(13, 2) < 60;
        }

        static void RecordFolder(UndoLog log, string path)
        {
            using var folder = Native.CreateFileW(Organizer.Long(path), Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_ALL,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            if (!folder.IsInvalid && Organizer.GetFileInformationByHandle(folder, out var info) &&
                (info.Attributes & Native.FILE_ATTRIBUTE_REPARSE_POINT) == 0)
                log.Write(FormattableString.Invariant($"folder\t{path}\t{info.VolumeSerialNumber}\t{((long)info.IndexHigh << 32) | info.IndexLow}\t{info.CreationTime}"));
        }

        /// <summary>Removes a folder the run made, if it is empty. A move between drives says too which folder it was: an empty one is made there again.</summary>
        static void RemoveCreatedFolder(string record, HashSet<string> made)
        {
            string[] parts = record.Split(JournalSeparator);
            // Older records only name a path. An empty replacement folder could have that same name.
            if (parts.Length != 5 && parts.Length != 9 || !uint.TryParse(parts[2], out uint volume) ||
                !ReadNumber(parts[3], out long id) || id == 0 || !ReadNumber(parts[4], out long created) || created <= 0) return;
            using var folder = Native.CreateFileW(Organizer.Long(parts[1]), DeleteAccess | Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_READ,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            if (!folder.IsInvalid && Organizer.GetFileInformationByHandle(folder, out var info) &&
                (info.Attributes & (Native.FILE_ATTRIBUTE_DIRECTORY | Native.FILE_ATTRIBUTE_REPARSE_POINT)) == Native.FILE_ATTRIBUTE_DIRECTORY &&
                info.VolumeSerialNumber == volume && (((long)info.IndexHigh << 32) | info.IndexLow) == id && info.CreationTime == created)
            {
                if (parts.Length == 9 && uint.TryParse(parts[6], out uint origin) && !Directory.Exists(Organizer.Long(parts[5])) &&
                    (Directory.EnumerateFileSystemEntries(Organizer.Long(parts[1])).Any() || !MakeAgain(parts[5], origin, made))) return;
                ScannedDelete.Unlink(folder, (FileAttributes)info.Attributes, out _);   // Windows only removes an empty folder
            }
        }

        static bool MakeAgain(string folder, uint origin, HashSet<string> made)
        {
            using var held = RestoreParent(folder, origin, made);
            return held != null;
        }

        /// <summary>A folder Undo had to make again gets the looks and the dates it had, once everything is back in it.</summary>
        static unsafe void DressFolder(string record, HashSet<string> made)
        {
            string[] parts = record.Split(JournalSeparator);
            if (parts.Length != 9 || !made.Contains(parts[5]) || !ReadNumber(parts[4], out long created) ||
                !uint.TryParse(parts[7], out uint looks) || !ReadNumber(parts[8], out long modified)) return;
            using var folder = Native.CreateFileW(Organizer.Long(parts[5]), 0x100 /* FILE_WRITE_ATTRIBUTES */, Native.FILE_SHARE_ALL,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            if (!folder.IsInvalid) Copy.CopyNative.SetBasic(folder.DangerousGetHandle(), created, modified, looks);
        }
    }

    /// <summary>The deepest folder that holds every path added to it.</summary>
    internal struct CommonFolder
    {
        string _folder;   // empty once they are on different drives

        internal string Path => string.IsNullOrEmpty(_folder) ? null : _folder;

        internal void Add(string path) => Add(path, 0, path.Length);

        /// <summary>The same for a path inside a line.</summary>
        internal void Add(string line, int start, int length)
        {
            if (_folder == null)
            {
                string path = line.Substring(start, length);
                _folder = FileTree.Above(path.TrimEnd('\\')) ?? path;
            }
            while (_folder.Length > 0 && !Holds(line, start, length)) _folder = FileTree.Above(_folder) ?? "";
        }

        bool Holds(string line, int start, int length) =>
            length >= _folder.Length && string.Compare(line, start, _folder, 0, _folder.Length, StringComparison.OrdinalIgnoreCase) == 0 &&
            (length == _folder.Length || _folder[_folder.Length - 1] == '\\' || line[start + _folder.Length] == '\\');
    }
}
