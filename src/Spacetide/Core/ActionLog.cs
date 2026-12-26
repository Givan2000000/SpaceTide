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
    /// Move or by Paste, or a run that removed files or brought them back.</summary>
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
        internal long Length = -1;   // the journal's, when it was read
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
        /// <param name="known">The same action as it was read before, if it was: a record that is as long as it was then says the same.</param>
        internal static void Read(LoggedAction action, LoggedAction known, CancellationToken stop)
        {
            if (action.Log != null) action.Removal = FileHistory.ReadRemoval(action.Log, stop) ?? new FileHistory.Removal { File = action.Log, Source = "" };   // (remembers them itself)
            if (action.Journal == null) return;
            try { action.Length = new FileInfo(action.Journal).Length; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            action.Run = known?.Run != null && action.Journal == known.Journal && action.Length >= 0 && action.Length == known.Length ? known.Run : OrganizeRun.ReadHistoryRun(action.Journal, stop);
        }

        /// <summary>Whether an item of the action, or a folder it names, is what the words ask for.</summary>
        /// <param name="row">What is known of the whole action: its title, its size and its time.</param>
        internal static bool Mentions(LoggedAction action, NameSearch.Query words, NameSearch.Row row, CancellationToken stop)
        {
            string title = row.Text;
            bool named = false;
            bool Is(string path, bool folder)
            {
                if (string.IsNullOrEmpty(path)) return false;
                named = true;
                (row.Name, row.Folder, row.Text, row.IsFolder) = (FileTree.NameIn(path), FileTree.FolderOf(path), path + "\n" + title, folder);
                return NameSearch.Matches(row, words);
            }
            if (action.Copy != null && (Is(action.Copy.Source, false) || Is(action.Copy.Target, true))) return true;
            string file = action.Record;
            if (file == null) return !named && NameSearch.Matches(row, words);
            try
            {
                using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                int read = 0;
                for (string line; (line = reader.ReadLine()) != null;)
                {
                    if ((++read & 1023) == 0) stop.ThrowIfCancellationRequested();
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
        byte[] _line = new byte[512];

        /// <summary>How much of each kind of file there is, by <see cref="FileCategory"/>.</summary>
        internal readonly long[] KindBytes = new long[(int)FileCategory.Folder + 1];
        internal readonly int[] KindCount = new int[(int)FileCategory.Folder + 1];
        internal bool Sized { get; private set; }

        internal int Count => _starts.Count;
        internal long SizeOf(int index) => _sizes[index];
        /// <summary>Put back from the Recycle Bin since.</summary>
        internal bool IsBack(Item item) => _back.Contains(item.Path);

        internal LogItems(LoggedAction action, CancellationToken stop)
        {
            _journal = action.Journal != null;
            _file = new FileStream(action.Record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            try
            {
                bool restores = action.Removal?.Source == "Recover";
                for (long start = 0; ReadLine() is int length && length >= 0; start = _file.Position)
                {
                    if ((_starts.Count & 1023) == 0) stop.ThrowIfCancellationRequested();
                    var item = Parse(Encoding.UTF8.GetString(_line, 0, length), _journal);
                    if (item.Path == null) continue;
                    if (item.Action == FileHistory.Restored && !restores)
                    {
                        _back.Add(item.Path);
                        continue;
                    }
                    _starts.Add(start);
                    _sizes.Add(item.Size);
                    int kind = (int)(item.Folder ? FileCategory.Folder : FileTypes.OfName(FileTree.NameIn(item.Path)));
                    KindCount[kind]++;
                    if (item.Size > 0) KindBytes[kind] += item.Size;
                    Sized |= item.Size > 0;
                }
            }
            catch
            {
                _file.Dispose();
                throw;
            }
        }

        // The next line's bytes, without its end; -1 after the last.
        int ReadLine()
        {
            int length = 0, next;
            while ((next = _file.ReadByte()) >= 0 && next != '\n')
            {
                if (length == _line.Length) Array.Resize(ref _line, length * 2);
                _line[length++] = (byte)next;
            }
            if (next < 0 && length == 0) return -1;
            return length > 0 && _line[length - 1] == '\r' ? length - 1 : length;
        }

        [System.Runtime.CompilerServices.IndexerName("At")]   // (Item is the type)
        internal Item this[int index]
        {
            get
            {
                lock (_file)
                {
                    _file.Position = _starts[index];
                    return Parse(Encoding.UTF8.GetString(_line, 0, Math.Max(0, ReadLine())), _journal);
                }
            }
        }

        /// <summary>The places of the items in another order.</summary>
        internal int[] Order(Func<Item, string> by, bool descending, CancellationToken stop)
        {
            if (by == null)
                return ParallelSort.Order(Count, (a, b) =>
                {
                    int c = _sizes[a].CompareTo(_sizes[b]);
                    return c == 0 ? a.CompareTo(b) : descending ? -c : c;
                }, stop) ?? ParallelSort.Positions(Count);
            var places = ParallelSort.Positions(Count);
            string[] keys = new string[Count], paths = new string[Count];
            for (int i = 0; i < keys.Length; i++)
            {
                if ((i & 1023) == 0) stop.ThrowIfCancellationRequested();
                var item = this[i];
                (keys[i], paths[i]) = (by(item), item.Path);
            }
            // as File Explorer orders names; what is alike goes by its path, because several threads wrote the record
            var order = Organizer.LogicalComparer.Instance;
            int way = descending ? -1 : 1;
            ParallelSort.Sort(places, (a, b) => order.Compare(keys[a], keys[b]) is int c && c != 0 ? way * c : order.Compare(paths[a], paths[b]) is int p && p != 0 ? p : a.CompareTo(b));
            return places;
        }

        /// <summary>An item from its line; without a path when the line is none (a title, a note, one cut off when power was lost).</summary>
        internal static Item Parse(string line, bool journal)
        {
            var parts = UndoLog.Read(line).Split('\t');
            if (parts.Length < 3 || line.IndexOf('\0') >= 0) return default;
            var item = new Item { Action = parts[0], Path = parts[1], Other = "", Size = -1, Folder = journal && Organize.OrganizeRun.IsFolder(line) };
            if (journal && (parts.Length < 4 || !(item.Action is "move" or "copy" or "kept" or "transfer"))) return default;
            if (journal) item.Other = parts[2];
            else if (parts.Length > 3) item.Other = parts[3];
            if (!item.Folder && long.TryParse(parts[journal ? 3 : 2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long size)) item.Size = size;
            return item;
        }

        public void Dispose() => _file.Dispose();
    }
}
