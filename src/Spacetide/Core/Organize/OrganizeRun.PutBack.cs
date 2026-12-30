using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Organize
{
    public static partial class OrganizeRun
    {
        // What Undo writes into a record, beside "undid" and the number of a line that is back. Versions before 1.6.0 pass over it.
        const string Now = "#now\t";     // the number of a line, then the line as it is right now: the item or a folder around it has another place or number
        const string Made = "#made\t";   // a folder that had to be made again, and its number
        const string Back = "#back\t";   // when the lines above it went back: from, to

        static long _tick;

        /// <summary>The time now, never the same twice: what was put back is gone through in the order it went.</summary>
        static long Tick()
        {
            for (; ; )
            {
                long last = Volatile.Read(ref _tick), now = Math.Max(DateTime.UtcNow.ToFileTimeUtc(), last + 1);
                if (Interlocked.CompareExchange(ref _tick, now, last) == last) return now;
            }
        }

        /// <summary>Opens a record to write to it. It can be in use for a moment, while it is packed.</summary>
        static FileStream OpenRecord(string file)
        {
            for (int tries = 0; ; tries++)
                try { return new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete); }
                catch (IOException ex) when (ex.HResult == unchecked((int)0x80070020) && tries < 60) { Thread.Sleep(50); }
        }

        /// <summary>Adds whole lines to the end of a record, or nothing.</summary>
        static void Append(FileStream record, string text)
        {
            long length = record.Seek(0, SeekOrigin.End);
            if (length > 0)
            {
                record.Seek(-1, SeekOrigin.End);
                int last = record.ReadByte();
                if (last != '\n' && last != '\r') text = "\r\n" + text;
            }
            byte[] data = UndoLog.Utf8.GetBytes(text);
            try
            {
                record.Write(data, 0, data.Length);
                record.Flush();
            }
            catch (IOException)
            {
                try { record.SetLength(length); }
                catch (IOException) { }
                throw;
            }
        }

        /// <summary>A line with its item at other places than it says.</summary>
        static string LineAt(string line, string from, string to)
        {
            var fields = line.Split(JournalSeparator);
            if (fields[0] == "folder") (fields[1], fields[5]) = (to, from);
            else (fields[1], fields[2]) = (from, to);
            return string.Join("\t", fields);
        }

        static bool ReadNow(string line, int number, out int which, out string there)
        {
            (which, there) = (0, null);
            if (!line.StartsWith(Now, StringComparison.Ordinal)) return false;
            int end = line.IndexOf('\t', Now.Length);
            if (end < 0 || !ReadNumber(line, Now.Length, end, out long at) || at <= 0 || at >= number) return false;
            (which, there) = ((int)at, UndoLog.Read(line.Substring(end + 1)));
            return true;
        }

        static long IdOf(string path)
        {
            using var item = Native.CreateFileW(Organizer.Long(path), Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_ALL,
                IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            return item.IsInvalid ? 0 : Native.FileIdOf(item.DangerousGetHandle());
        }

        // Where the items of these lines are that go back now, and which are folders that went with all in them.
        static IEnumerable<(string, bool)> PlacesOf(List<string> lines, byte[] restored)
        {
            for (int i = 1; i < lines.Count; i++)
            {
                string line = lines[i];
                if (restored[i] == 1 || restored[i] == 3) continue;
                if (line.StartsWith("folder\t", StringComparison.Ordinal)) yield return (line.Split(JournalSeparator)[1], false);
                else if (ItemPaths(line, out _, out int to, out int size) && size != 0) yield return (line.Substring(to, size - 1 - to), line[0] == 't' && IsFolder(line));
            }
        }

        // Of a later run only some of its items went back: the folders it made for others stay as they are.
        static void KeepTouched(List<string> folders, List<string> lines, byte[] restored, HashSet<string> wanted)
        {
            var touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < restored.Length; i++)
                if (restored[i] == 2 && ItemPaths(lines[i], out _, out int to, out int size) && size != 0)
                    for (string above = Path.GetDirectoryName(lines[i].Substring(to, size - 1 - to)); above != null && touched.Add(above);) above = Path.GetDirectoryName(above);
            folders.RemoveAll(record => wanted?.Contains(record) != true && !touched.Contains(record.Split(JournalSeparator)[1]));
        }

        // Writes into a record what is back.
        sealed class UndoNotes
        {
            readonly FileStream _record;
            readonly HashSet<int> _written = new HashSet<int>();
            readonly Dictionary<int, string> _other = new Dictionary<int, string>();
            readonly StringBuilder _text = new StringBuilder();
            readonly long _began = Tick();

            readonly PutBackSince _since;

            internal UndoNotes(FileStream record, PutBackSince since) => (_record, _since) = (record, since);

            void Line(string mark, long number, string rest = null)
            {
                _text.Append(mark).Append(number.ToString(CultureInfo.InvariantCulture));
                if (rest != null) _text.Append('\t').Append(rest);
                _text.Append("\r\n");
            }

            void Write()
            {
                Line(Back, _began, Tick().ToString(CultureInfo.InvariantCulture));
                string text = _text.ToString();
                _text.Clear();
                Append(_record, text);
            }

            static string With(string line, long id)
            {
                var fields = line.Split(JournalSeparator);
                fields[6] = id.ToString(CultureInfo.InvariantCulture);
                return string.Join("\t", fields);
            }

            /// <summary>An item that is back had another number already, from an earlier Undo.</summary>
            internal void Had(int index, string line, long id)
            {
                _since.Now(line, id);
                if (id != 0) lock (_other) _other[index] = With(line, id);
            }

            /// <summary>An item came back from another drive and has another number there. That is on record before it goes where it was.</summary>
            internal void Came(int index, string line, long id)
            {
                if (line.Split(JournalSeparator).Length < 7) return;
                Line(Now, index, With(line, id));
                Line("undid\t", index);
                try
                {
                    Write();
                    _written.Add(index);
                }
                catch (IOException) { }   // (no room: written with the others at the end, or said there)
            }

            /// <summary>All that is back, at the end.</summary>
            /// <param name="complete">All of the record is: only what is different now is noted.</param>
            internal void Finish(byte[] restored, List<string> lines, WayBack.Part part, HashSet<string> made, bool complete)
            {
                for (int i = 0; i < restored.Length; i++)
                {
                    if (restored[i] != 2 || _written.Contains(i)) continue;
                    if (_other.TryGetValue(i, out string other)) Line(Now, i, other);
                    else if (part?.Elsewhere.ContainsKey(i) == true) Line(Now, i, lines[i]);
                    if (!complete) Line("undid\t", i);
                }
                foreach (string folder in made)
                {
                    using var handle = Native.CreateFileW(Organizer.Long(folder), Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_ALL,
                        IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_BACKUP_SEMANTICS | Native.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
                    if (!handle.IsInvalid) Line(Made, Native.FileIdOf(handle.DangerousGetHandle()), folder);
                }
                Write();
            }
        }

        /// <summary>
        /// What Undo brought back since a run, from the records of later runs. Such an item is still the one the run left there,
        /// though its last change is another now, and its number too where it was on another drive meanwhile. The records are read
        /// once something does not match, and only for the places asked about. What happened is gone through in its order, as a
        /// folder that got another name since took along what is in it.
        /// </summary>
        internal sealed class PutBackSince
        {
            sealed class Span { internal long From, To; }   // one Undo, from its beginning to its end

            struct Item
            {
                internal long Size, Modified, Created, Id;   // a folder: size -1
                internal Span When;
            }

            sealed class Step
            {
                internal string[] Row;
                internal int Line;
                internal bool Undone;
                internal Span When, Ran;   // Ran: the move that is back, from its first item to its end
                internal (long, int) Order => (When.From, Undone ? -Line : Line);
            }

            readonly string _file;
            readonly Func<IEnumerable<(string Path, bool Folder)>> _places;
            readonly object _lock = new object();
            Dictionary<string, List<Item>> _items;                                      // null: not read yet
            readonly Dictionary<string, List<Span>> _folders = new Dictionary<string, List<Span>>(StringComparer.OrdinalIgnoreCase);
            readonly List<Step> _own = new List<Step>();
            readonly Span _now = new Span { From = Tick(), To = long.MaxValue };

            /// <param name="places">Where the items are, and which of them are folders that went with all in them.</param>
            internal PutBackSince(string file, Func<IEnumerable<(string, bool)>> places) => (_file, _places) = (file, places);

            /// <summary>Whether Undo brought this item back here, and the number it has now (0: the drive keeps none).</summary>
            internal bool IsBack(string path, bool folder, long size, long modified, long created, out long id)
            {
                id = 0;
                foreach (var item in At(path))
                    if (folder ? item.Size < 0 : item.Size == size && item.Modified == modified && item.Created == created)
                    {
                        id = item.Id;
                        return true;
                    }
                return false;
            }

            /// <summary>Whether this file is as Undo brought it back here.</summary>
            internal bool Is(string path, long id, long size, long modified, long created, long changed)
            {
                foreach (var item in At(path))
                    if (item.Id == id && item.Size == size && item.Modified == modified && item.Created == created && During(item.When, changed)) return true;
                return false;
            }

            /// <summary>Whether Undo made this folder again, or brought it back here.</summary>
            internal bool MadeAgain(string folder, long id)
            {
                foreach (var item in At(folder)) if (item.Id == id && item.Size < 0) return true;
                return false;
            }

            /// <summary>Whether a folder changed at this time because Undo gave it its name back, or put something back in it.</summary>
            internal bool Touched(string folder, long time)
            {
                lock (_lock)
                {
                    Read();
                    return _folders.TryGetValue(folder, out var times) && times.Any(when => During(when, time));
                }
            }

            /// <summary>A line of the run itself is back: a folder with what is in it, or an item with another number than its line says.</summary>
            internal void Now(string line, long id = -1)
            {
                var row = line.Split(JournalSeparator);
                if (id >= 0) row[6] = id.ToString(CultureInfo.InvariantCulture);
                var step = new Step { Row = row, Undone = true, When = _now };
                lock (_lock)
                {
                    _own.Add(step);
                    if (_items != null) Do(step);
                }
            }

            // (a file's times are those of the last tick of the clock)
            static bool During(Span when, long time) => time >= when.From - 500_000 && time <= when.To;

            Item[] At(string path)
            {
                lock (_lock)
                {
                    Read();
                    return _items.TryGetValue(path, out var items) ? items.ToArray() : None;
                }
            }
            static readonly Item[] None = new Item[0];

            void Read()
            {
                if (_items != null) return;
                // A folder these places are in can have had other names: what was put back there before counts too.
                var sought = new Sought();
                var known = new Dictionary<string, (long, int)>(StringComparer.OrdinalIgnoreCase);
                bool more = true;
                void Know(string path, bool folder, (long, int) until)
                {
                    if (folder && !sought.Folders.Contains(path)) more = true;
                    sought.Add(path, folder);
                    if (known.TryGetValue(path, out var at) && at.CompareTo(until) >= 0) return;
                    known[path] = until;
                    more = true;
                }
                foreach (var (path, folder) in _places()) Know(path, folder, (long.MaxValue, 0));
                // (an earlier run can have been undone since too: its record was written to again then)
                long began = HistoryTime(_file).ToFileTime();
                var files = HistoryFiles().Where(file => File.GetLastWriteTimeUtc(file).ToFileTimeUtc() >= began).ToList();
                var steps = new List<Step>();
                while (more)
                {
                    more = false;
                    sought.Ready();
                    steps.Clear();
                    Parallel.ForEach(files, file =>
                    {
                        List<Step> found = null;
                        try { found = Read(file, sought); }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // (cleared meanwhile: what it would explain stays unexplained)
                        if (found?.Count > 0) lock (steps) steps.AddRange(found);
                    });
                    steps.RemoveAll(step => step.When.From <= began);
                    steps.AddRange(_own);
                    foreach (var step in steps.OrderByDescending(step => step.Order))
                    {
                        if (step.Row[0][0] == '#' || step.Row[0] == "folder" || !IsFolder(string.Join("\t", step.Row))) continue;
                        string now = step.Row[step.Undone ? 1 : 2], was = step.Row[step.Undone ? 2 : 1];
                        foreach (var place in known.Where(place => place.Value.CompareTo(step.Order) > 0).ToList())
                            if (Safety.Holds(now, place.Key) || string.Equals(now, place.Key, StringComparison.OrdinalIgnoreCase))
                                Know(was + place.Key.Substring(now.Length), sought.Folders.Contains(place.Key), step.Order);
                            else if (sought.Folders.Contains(place.Key) && Safety.Holds(place.Key, now)) Know(was, true, step.Order);
                    }
                }
                _items = new Dictionary<string, List<Item>>(StringComparer.OrdinalIgnoreCase);
                foreach (var step in steps.OrderBy(step => step.Order)) Do(step);
            }

            static List<Step> Read(string file, Sought sought)
            {
                var steps = new List<Step>();
                var rows = new Dictionary<int, string>();   // the lines that touch such a place
                var back = new List<(int Line, string Row)>();   // those of them that are back since the last time was noted
                var folders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // those the run made there, by their lines
                var gone = new HashSet<(string, long)>();
                Span when = null, ran = null, began = new Span { From = HistoryTime(file).ToFileTime() };
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = UndoLog.Reader(stream);
                int number = 0;
                for (string line; (line = reader.ReadLine()) != null; number++)
                {
                    if (line.Length < 5) continue;
                    if (line[0] == '#')
                    {
                        if (ReadNow(line, number, out int which, out string there))
                        {
                            if (Hits(there, sought)) Add(which, there);
                            else rows.Remove(which);
                        }
                        else if (line.StartsWith(Made, StringComparison.Ordinal)) back.Add((0, UndoLog.Read(line)));
                        else if (line.StartsWith(Back, StringComparison.Ordinal))
                        {
                            var times = line.Split(JournalSeparator);
                            if (times.Length != 3 || !ReadNumber(times[1], out long from) || !ReadNumber(times[2], out long to)) { when = null; continue; }
                            if (when?.From != from) when = new Span { From = from };
                            when.To = to;   // (later when it was still at it)
                            Done();
                        }
                    }
                    else if (line.StartsWith("undid\t", StringComparison.Ordinal))
                    {
                        if (!ReadNumber(line, 6, line.Length, out long at) || !rows.TryGetValue((int)at, out string row)) continue;
                        back.Add(((int)at, row));
                        rows.Remove((int)at);
                    }
                    else if (Hits(line, sought))
                    {
                        Add(number, line = UndoLog.Read(line));
                        if (line[0] != 'f') steps.Add(new Step { Row = line.Split(JournalSeparator), Line = number, When = began });
                    }
                }
                if (when == null || !file.EndsWith(".undone", StringComparison.OrdinalIgnoreCase)) return steps;
                foreach (var row in rows) back.Add((row.Key, row.Value));   // all of the run is back: the last of it with the last time noted
                Done();
                return steps;

                void Add(int at, string row)
                {
                    rows[at] = row;
                    if (row[0] == 'f') folders[row.Split(JournalSeparator)[1]] = at;
                }
                void Done()
                {
                    foreach (var (at, row) in back)
                    {
                        var step = new Step { Row = row.Split(JournalSeparator), Line = at, Undone = true, When = when };
                        steps.Add(step);
                        if (step.Row[0] == "transfer" && step.Row.Length > 7 && ReadNumber(step.Row[7], out long first))
                        {
                            step.Ran = ran ??= new Span { From = first, To = began.From + 20_000_000 };
                            ran.From = Math.Min(ran.From, first);
                        }
                        if (folders.Count == 0 || at == 0 || step.Row[0] == "folder") continue;
                        // A folder the run had made for it can be gone with it.
                        for (string above = Path.GetDirectoryName(step.Row[2]); above != null && folders.TryGetValue(above, out int made) && gone.Add((above, when.From)); above = Path.GetDirectoryName(above))
                            steps.Add(new Step { Row = new[] { "folder", above }, Line = made, Undone = true, When = when });
                    }
                    back.Clear();
                }
            }

            static bool Hits(string line, Sought sought)
            {
                if (line.StartsWith("folder\t", StringComparison.Ordinal))
                {
                    int end = line.IndexOf('\t', 7);
                    return end > 0 && sought.Hits(line, 7, end, true);
                }
                if (!ItemPaths(line, out int from, out int to, out int size) || size == 0) return false;
                bool folder = IsFolder(line);
                return sought.Hits(line, from, to - 1, folder) || sought.Hits(line, to, size - 1, folder);
            }

            void Do(Step step)
            {
                var row = step.Row;
                void Touch(string folder, Span when = null)
                {
                    if (string.IsNullOrEmpty(folder)) return;
                    if (!_folders.TryGetValue(folder, out var times)) _folders[folder] = times = new List<Span>();
                    if (!times.Contains(when ?? step.When)) times.Add(when ?? step.When);
                }
                void Here(string path, Item item)
                {
                    if (!_items.TryGetValue(path, out var list)) _items[path] = list = new List<Item>();
                    list.Add(item);
                }
                if (row[0] == "folder")   // (one the run had made, gone again)
                {
                    Touch(Path.GetDirectoryName(row[1]));
                    return;
                }
                if (row[0] == "#made")
                {
                    if (row.Length != 3 || !ReadNumber(row[1], out long number)) return;
                    Touch(row[2]);
                    Touch(Path.GetDirectoryName(row[2]));
                    Here(row[2], new Item { Id = number, Size = -1 });
                    return;
                }
                bool folder = IsFolder(string.Join("\t", row));
                string was = row[step.Undone ? 2 : 1], now = row[step.Undone ? 1 : 2];
                if (folder && !string.Equals(was, now, StringComparison.OrdinalIgnoreCase))
                {
                    Follow(_items, was, now);
                    Follow(_folders, was, now);
                }
                else if (!folder) _items.Remove(was);
                if (!step.Undone) return;
                Touch(Path.GetDirectoryName(row[1]));
                Touch(Path.GetDirectoryName(row[2]));
                // (a move works in a folder of its own at its target, which can be above the one the item came to)
                if (step.Ran != null) for (string above = Path.GetDirectoryName(row[2]); above != null; above = Path.GetDirectoryName(above)) Touch(above, step.Ran);
                if (row[0] == "kept" || row.Length < 7 || !ReadNumber(row[3], out long size) || !ReadNumber(row[4], out long modified) ||
                    !ReadNumber(row[5], out long created) || !ReadNumber(row[6], out long id)) return;
                if (OnFat(row[1])) id = 0;   // (a file's number there is where its folder lists it)
                if (folder)
                {
                    Touch(row[1]);
                    Here(row[1], new Item { Id = id, Size = -1 });
                }
                else Here(row[1], new Item { Size = size, Modified = modified, Created = created, Id = id, When = step.When });
            }

            // What is known of a folder, and of all in it, goes with it.
            static void Follow<T>(Dictionary<string, List<T>> known, string was, string now)
            {
                foreach (string path in known.Keys.Where(path => Safety.Holds(was, path) || string.Equals(was, path, StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    string there = now + path.Substring(was.Length);
                    if (known.TryGetValue(there, out var list)) list.AddRange(known[path]);
                    else known[there] = known[path];
                    known.Remove(path);
                }
            }

            readonly Dictionary<char, bool> _fat = new Dictionary<char, bool>();
            bool OnFat(string path)
            {
                if (path.Length < 3 || path[1] != ':') return false;
                if (!_fat.TryGetValue(path[0], out bool fat))
                    _fat[path[0]] = fat = VolumeInfo.Query(path.Substring(0, 3)).FileSystem.IndexOf("FAT", StringComparison.OrdinalIgnoreCase) >= 0;
                return fat;
            }
        }
    }
}
