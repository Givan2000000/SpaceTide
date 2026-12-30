using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;

namespace Spacetide.Core
{
    /// <summary>One thing SpaceTide did to files: a rename or move that Undo can put back (its journal), a copy or move by Copy /
    /// Move or by Paste, or a run that removed files, made them or brought them back.</summary>
    internal sealed class LoggedAction
    {
        internal DateTime When;
        /// <summary>The record of its items: a journal, or a log of the file history.  A copy has none.</summary>
        internal string Journal, Log;
        internal CopyHistory.Entry Copy;
        internal string Record => Journal ?? Log;

        // what the records say, once they are read
        internal OrganizeRun.Run Run;
        internal FileHistory.Removal Removal;
        internal (long Length, DateTime Written)? Stamp;
    }

    /// <summary>All that SpaceTide did to files on this PC, put together from what each tool writes down.</summary>
    internal static class ActionLog
    {
        /// <summary>Every action, the newest first, by the names of the records alone: none of them is opened.</summary>
        internal static List<LoggedAction> All()
        {
            var actions = new List<LoggedAction>();
            var journals = new Dictionary<string, LoggedAction>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in OrganizeRun.HistoryFiles())
            {
                var action = new LoggedAction { When = OrganizeRun.HistoryTime(file), Journal = file };
                actions.Add(action);
                journals[Path.GetFileNameWithoutExtension(file)] = action;
            }
            // A key is only looked up among the journals found: a line of the copy history is never a file to open.  Either of
            // the two can be gone before the other.
            foreach (var copy in CopyHistory.Read())
            {
                if (!string.IsNullOrEmpty(copy.UndoKey) && journals.TryGetValue(copy.UndoKey, out var paired) && paired.Copy == null)
                {
                    paired.Copy = copy;
                    paired.When = copy.When;
                }
                else actions.Add(new LoggedAction { When = copy.When, Copy = copy });
            }
            foreach (var (log, when) in FileHistory.Logs()) actions.Add(new LoggedAction { When = when, Log = log });
            return actions.OrderByDescending(a => a.When).ToList();   // (at the same moment they stay in this order)
        }

        /// <summary>Reads what the record of an action says of it as a whole.</summary>
        /// <param name="known">The previous reading, reusable while the journal's length and write time agree.</param>
        internal static void Read(LoggedAction action, LoggedAction known, CancellationToken stop)
        {
            if (action.Log != null) action.Removal = FileHistory.ReadRemoval(action.Log, stop) ?? new FileHistory.Removal { File = action.Log, Source = "" };   // (remembers them itself)
            if (action.Journal == null) return;
            var stamp = FileHistory.Stamp(action.Journal);
            action.Run = known?.Run != null && action.Journal == known.Journal && stamp.HasValue && stamp == known.Stamp
                ? known.Run : OrganizeRun.ReadHistoryRun(action.Journal, stop);
            action.Stamp = stamp;
        }

        /// <summary>Whether an item of the action, or a folder it names, is what the words ask for.</summary>
        /// <param name="row">What is known of the whole action: its title, its size and its time.</param>
        internal static bool Mentions(LoggedAction action, NameSearch.Query words, NameSearch.Row row, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            // The time and size belong to the action. No entry can add to them, or take a word out of its title.
            if (!words.ReadsName || words.Problem != null) return NameSearch.Matches(row, words);
            bool plain = words.Extra == null && !words.IsRegex && words.Patterns.Length == 0;
            if (plain && NameSearch.Matches(row, words)) return true;
            bool pathOnly = plain && words.Words.Length == 1 && words.Words[0].IndexOf('\n') < 0;
            string title = row.Text;
            bool named = false;
            bool Is(string path, bool folder)
            {
                if (string.IsNullOrEmpty(path)) return false;
                named = true;
                row.Name = plain ? "" : FileTree.NameIn(path);
                if ((words.Asked & NameSearch.RowFacts.Path) != 0) row.Folder = FileTree.FolderOf(path);
                row.Text = pathOnly ? path : words.ReadsText ? path + "\n" + title : null;
                row.IsFolder = folder;
                return NameSearch.Matches(row, words);
            }
            if (action.Copy != null && (Is(action.Copy.Source, false) || Is(action.Copy.Target, true))) return true;
            string file = action.Record;
            if (file == null) return !named && NameSearch.Matches(row, words);
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = UndoLog.Reader(stream);
                int read = 0;
                for (string line; (line = reader.ReadLine()) != null;)
                {
                    if ((++read & 1023) == 0)
                    {
                        stop.ThrowIfCancellationRequested();
                        if (words.Problem != null) return false;
                    }
                    var item = LogItems.Parse(line, action.Journal != null);
                    if (Is(item.Path, item.Folder) || Is(item.Other, item.Folder)) return true;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // (an Undo renamed it just now)
            return !named && NameSearch.Matches(row, words);
        }
    }

    /// <summary>
    /// The items of one action, each read from its record when it is looked at: a record of a million items costs sixteen bytes
    /// for each while it is open.
    /// </summary>
    internal sealed class LogItems : IDisposable
    {
        internal struct Item
        {
            /// <summary>What became of it, in the words of the record; its path; where it went, or the copy that was kept.</summary>
            public string Action, Path, Other;
            /// <summary>-1 where it was not known.</summary>
            public long Size;
            public bool Folder;
        }

        readonly FileStream _file;
        readonly bool _journal;
        readonly List<long> _starts = new List<long>(), _sizes = new List<long>();
        readonly HashSet<string> _back = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        byte[] _lines = new byte[16384];
        int _at, _end;
        long Position => _file.Position - (_end - _at);

        /// <summary>How much of each kind of file there is, by <see cref="FileCategory"/>.</summary>
        internal readonly long[] KindBytes = new long[(int)FileCategory.Folder + 1];
        internal readonly int[] KindCount = new int[(int)FileCategory.Folder + 1];
        internal long Largest { get; private set; }
        internal bool Sized => Largest > 0;

        internal int Count => _starts.Count;
        /// <summary>Put back from the Recycle Bin since.</summary>
        internal bool IsBack(Item item) => _back.Contains(item.Path);

        internal LogItems(LoggedAction action, CancellationToken stop)
        {
            _journal = action.Journal != null;
            _file = new FileStream(action.Record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            try
            {
                bool restores = action.Removal?.Source == "Recover";
                int read = 0;
                for (long start = 0; ReadLine() is string line; start = Position)
                {
                    if ((read++ & 1023) == 0) stop.ThrowIfCancellationRequested();
                    var item = ReadItem(line, _journal, listing: true);
                    if (item.Path == null || item.Action is FileHistory.Emptied or FileHistory.Unregistered or FileHistory.Uninstalled) continue;
                    if (item.Action == FileHistory.Restored && !restores)
                    {
                        _back.Add(item.Path);
                        continue;
                    }
                    _starts.Add(start);
                    _sizes.Add(item.Size);
                    int kind = (int)(item.Folder ? FileCategory.Folder : FileTypes.OfPath(item.Path));
                    KindCount[kind]++;
                    if (item.Size > 0) KindBytes[kind] += item.Size;
                    if (item.Size > Largest) Largest = item.Size;
                }
            }
            catch
            {
                _file.Dispose();
                throw;
            }
        }

        // Find lines in the input buffer. Only a line spanning two reads has to move.
        // Positions stay in bytes even when a UTF-8 character crosses the boundary.
        string ReadLine(int block = int.MaxValue)
        {
            int first = _at;
            for (;;)
            {
                int stop = Array.IndexOf(_lines, (byte)'\n', _at, _end - _at);
                if (stop >= 0)
                {
                    _at = stop + 1;
                    if (stop > first && _lines[stop - 1] == '\r') stop--;
                    return Encoding.UTF8.GetString(_lines, first, stop - first);
                }
                _at = _end - first;
                if (_at == _lines.Length) Array.Resize(ref _lines, _at * 2);
                else if (_at != 0 && first != 0) Buffer.BlockCopy(_lines, first, _lines, 0, _at);
                first = 0;
                _end = _at + _file.Read(_lines, _at, Math.Min(block, _lines.Length - _at));
                block = int.MaxValue;
                if (_end == _at)
                    return _at == 0 ? null : Encoding.UTF8.GetString(_lines, 0, _lines[_at - 1] == '\r' ? _at - 1 : _at);
            }
        }

        [System.Runtime.CompilerServices.IndexerName("At")]   // (Item is the type)
        internal Item this[int index] => ReadAt(index, -1);

        // Only reuse read-ahead in the same pass. Start each pass with previous = -1.
        internal Item ReadAt(int index, int previous)
        {
            lock (_file)
            {
                try
                {
                    long start = _starts[index];
                    int block = int.MaxValue;
                    long ahead = _file.Position - start;
                    if (previous >= 0 && ahead >= 0 && ahead <= _end - _at)
                        _at = _end - (int)ahead;   // step past notes and unselected rows
                    else
                    {
                        // The record may have changed since the last row was displayed.
                        if (ahead != 0) _file.Position = start;
                        _at = _end = 0;
                        if (previous < 0 || index != previous + 1)
                            block = index + 1 < Count ? (int)Math.Min(_lines.Length, _starts[index + 1] - start) : 512;
                    }
                    if (ReadLine(block) is string line)
                    {
                        var item = Parse(line, _journal);
                        if (item.Path != null) return item;
                    }
                }
                catch (IOException) { _at = _end = 0; }
                return Unavailable;
            }
        }

        /// <summary>The places of the items in another order, or null if they are already in that order.</summary>
        internal int[] Order(Func<Item, string> by, bool descending, CancellationToken stop)
        {
            if (by == null)
                return ParallelSort.Order(Count, (a, b) =>
                {
                    int c = _sizes[a].CompareTo(_sizes[b]);
                    return c == 0 ? a.CompareTo(b) : descending ? -c : c;
                }, stop);
            string[] keys = new string[Count], paths = new string[Count];
            for (int i = 0; i < keys.Length; i++)
            {
                if ((i & 1023) == 0) stop.ThrowIfCancellationRequested();
                var item = ReadAt(i, i - 1);
                (keys[i], paths[i]) = (by(item), item.Path);
            }
            // as File Explorer orders names; what is alike goes by its path, because several threads wrote the record
            var order = Organizer.LogicalComparer.Instance;
            int way = descending ? -1 : 1;
            return ParallelSort.Order(Count, (a, b) => order.Compare(keys[a], keys[b]) is int c && c != 0 ? way * c : order.Compare(paths[a], paths[b]) is int p && p != 0 ? p : a.CompareTo(b), stop);
        }

        static Item Unavailable => new Item { Action = "Record unavailable", Path = "", Other = "", Size = -1 };

        /// <summary>An item from its line, without a path when the line is none (a title, a note, one cut off when power was lost).</summary>
        internal static Item Parse(string line, bool journal) => ReadItem(line, journal, listing: false);

        static Item ReadItem(string line, bool journal, bool listing)
        {
            // Leave the remaining fields (timestamps, identities and Undo data) in the line.
            line = UndoLog.Read(line);
            int first, next, size, end;
            bool folder = false;
            if (journal)
            {
                if (!OrganizeRun.ItemPaths(line, out first, out next, out size)) return default;
                if (size == 0) return listing ? Unavailable : default;   // counted, but the destination may have been cut off
                end = line.IndexOf('\t', size);
                folder = OrganizeRun.IsFolder(line);
            }
            else
            {
                first = line.IndexOf('\t') + 1;
                if (first <= 1 || line.IndexOf('\0') >= 0) return default;
                size = line.IndexOf('\t', first) + 1;
                if (size <= first + 1) return default;
                next = line.IndexOf('\t', size) + 1;
                end = next == 0 ? -1 : line.IndexOf('\t', next);
            }
            if (end < 0) end = line.Length;
            // The index needs the source and size. It checks actions only in file history.
            var item = new Item { Action = listing && journal ? null : line.Substring(0, first - 1),
                Path = line.Substring(first, (journal ? next : size) - first - 1),
                Other = listing || next == 0 ? "" : line.Substring(next, (journal ? size - 1 : end) - next), Size = -1, Folder = folder };
            if (!folder && OrganizeRun.ReadNumber(line, size, journal || next == 0 ? end : next - 1, out long bytes)) item.Size = bytes;
            return item;
        }

        public void Dispose() => _file.Dispose();
    }
}
