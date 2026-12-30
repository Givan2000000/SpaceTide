using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;

namespace Spacetide.UI
{
    public static partial class Export
    {
        internal static int WritePanel(Views.FolderContents folder, int[] shown, string file, CancellationToken stop) =>
            WriteList(file, stop, shown.Length, (row, i) => row.Panel(folder, shown[i]),
                Words.Get("Name"), Words.Get("Type"), Words.Get("Size (bytes)"), Words.Get("Last change"), Words.Get("Path"));

        // Each list gets a fresh row writer. The path prefix it caches belongs to that folder alone.
        internal static int WritePanels((Views.FolderContents All, int[] Shown, string Location)[] panels, string file, CancellationToken stop)
        {
            int count = panels.Sum(panel => panel.Shown.Length);
            return WriteSheet(file, stop, count, writer =>
            {
                for (int i = 0; i < panels.Length; i++)
                {
                    var (all, shown, location) = panels[i];
                    if (shown.Length == 0) continue;
                    string prefix = (i + 1).ToString(CultureInfo.InvariantCulture) + "," + Quote(location) + ",";
                    WriteRows(writer, stop, shown.Length, (row, at) => row.Panel(all, shown[at], prefix));
                }
            }, Words.Get("Panel"), Words.Get("Location"), Words.Get("Name"), Words.Get("Type"), Words.Get("Size (bytes)"), Words.Get("Last change"), Words.Get("Path"));
        }

        internal static int WriteHistory(List<Views.LogEntry> entries, string kind, string file, CancellationToken stop) =>
            WriteList(file, stop, entries.Count, (row, i) => row.History(entries[i]),
                kind, Words.Get("Items"), Words.Get("When"), Words.Get("Size (bytes)"), Words.Get("Time (seconds)"), Words.Get("Where"), Words.Get("Result"));

        /// <summary>What failed: a line for each file, with its reason.</summary>
        internal static int WriteErrors(List<Views.LogEntry> entries, string file, CancellationToken stop)
        {
            var lines = entries.SelectMany(entry => Enumerable.Range(0, Math.Max(1, ((Views.ErrorSource.Entry)entry).Error.Files.Length)).Select(at => (Entry: (Views.ErrorSource.Entry)entry, At: at))).ToArray();
            return WriteList(file, stop, lines.Length, (row, i) => row.Error(lines[i].Entry, lines[i].At),
                Words.Get("Tool"), Words.Get("When"), Words.Get("Error"), Words.Get("Path"), Words.Get("Reason"));
        }

        static int WriteList(string file, CancellationToken stop, int count, Action<CsvRowWriter, int> write, params string[] columns) =>
            WriteSheet(file, stop, count, writer => WriteRows(writer, stop, count, write), columns);

        static void WriteRows(StreamWriter writer, CancellationToken stop, int count, Action<CsvRowWriter, int> write)
        {
            var csv = new CsvBatch(writer, count, stop, write);
            for (int i = 0; i < count; i++)
            {
                if ((i & 511) == 0) CheckWriting(stop);
                csv.Add(i);
            }
            csv.Flush();
        }

        static int WriteSheet(string file, CancellationToken stop, int count, Action<StreamWriter> write, params string[] columns)
        {
            Views.ExploreView.WriteExport(file, temp =>
            {
                CheckWriting(stop);
                using (var writer = OpenCsv(temp, count))
                {
                    writer.WriteLine(string.Join(",", Array.ConvertAll(columns, Quote)));
                    write(writer);
                }
                CheckWriting(stop);   // Stop during the final row or flush must still preserve the old report.
            });
            return count;
        }

        // The parallel workers write their bytes directly. The outer writer normally
        // only needs the header, and a large buffer would go on the large object heap.
        static StreamWriter OpenCsv(string file, long rows) =>
            new StreamWriter(file, false, new UTF8Encoding(true), rows < 256 || CsvBatch.ParallelRows(rows) ? 1024 : 16384);

        static void CheckWriting(CancellationToken stop)
        {
            WorkPause.Point(stop);
            stop.ThrowIfCancellationRequested();
        }

        sealed class CsvRowWriter
        {
            // Categories are fixed labels. Some contain commas, so quote them once for all rows.
            static readonly string[] CsvTypes = Array.ConvertAll((FileCategory[])Enum.GetValues(typeof(FileCategory)),
                category => Quote(FileTypes.Name(category)));
            readonly TextWriter _writer;
            readonly char[] _digits = new char[20];
            readonly char[] _date = "0000-00-00 00:00:00".ToCharArray();
            int _parent = -1, _firstNameLength;
            string _firstPath, _prefix;
            bool _plainPrefix;
            char[] _letters = new char[256];   // a name's letters, written straight from here

            internal CsvRowWriter(TextWriter writer) { _writer = writer; }

            void Number(long value)
            {
                int start = _digits.Length;
                ulong magnitude = value < 0 ? (ulong)(-(value + 1)) + 1 : (ulong)value;
                do
                {
                    ulong next = magnitude / 10;
                    _digits[--start] = (char)('0' + (magnitude - next * 10));
                    magnitude = next;
                } while (magnitude != 0);
                if (value < 0) _digits[--start] = '-';
                _writer.Write(_digits, start, _digits.Length - start);
            }

            void Pair(int start, int value)
            {
                _date[start] = (char)('0' + value / 10);
                _date[start + 1] = (char)('0' + value % 10);
            }

            void Cell(string text)
            {
                _writer.Write(Quote(text));
                _writer.Write(',');
            }

            internal void Panel(Views.FolderContents folder, int at, string prefix = null)
            {
                if (prefix != null) _writer.Write(prefix);
                string name = folder.Name(at), quoted = Quote(name);
                _writer.Write(quoted);
                _writer.Write(',');
                Cell(folder.Type(at));
                long size = folder.Drive(at)?.TotalBytes ?? folder.Size(at);
                if (size >= 0) Number(size);
                _writer.Write(',');
                Date(folder.Modified(at));
                _writer.Write(',');
                if (_prefix == null && folder.Folder != null)
                {
                    _prefix = FileTree.Join(folder.Folder, "");
                    _plainPrefix = Quote(_prefix) == _prefix;
                }
                if (_plainPrefix && name == quoted)
                {
                    _writer.Write(_prefix);
                    _writer.WriteLine(name);
                }
                else _writer.WriteLine(Quote(folder.Path(at)));
            }

            internal void History(Views.LogEntry entry)
            {
                Cell(entry.Title);
                Cell(entry.What);
                Date(entry.When);
                _writer.Write(',');
                long size = entry.Bytes;
                if (size >= 0) Number(size);
                _writer.Write(',');
                Cell(entry.Took?.TotalSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                Cell(entry.Where);
                string result = entry.Note;
                void Add(string text)
                {
                    if (!string.IsNullOrEmpty(text)) result = string.IsNullOrEmpty(result) ? text : result + " " + text;
                }
                Add(entry.Status);
                Add(entry.Result);
                _writer.WriteLine(Quote(result));
            }

            internal void Error(Views.ErrorSource.Entry entry, int at)
            {
                var (path, reason) = at < entry.Error.Files.Length ? entry.Error.Files[at] : ("", "");
                Cell(entry.Title);
                Date(entry.When);
                _writer.Write(',');
                Cell(entry.Error.Text);
                Cell(path);
                _writer.WriteLine(Quote(reason));
            }

            void Date(long fileTime) => Date(Format.FromFileTime(fileTime));

            void Date(DateTime d)
            {
                if (d == DateTime.MinValue) return;
                int year = d.Year;
                Pair(0, year / 100);
                Pair(2, year % 100);
                Pair(5, d.Month);
                Pair(8, d.Day);
                Pair(11, d.Hour);
                Pair(14, d.Minute);
                Pair(17, d.Second);
                _writer.Write(_date, 0, _date.Length);
            }

            void WritePath(FileTree tree, int node)
            {
                int parent = tree.Parent[node], length = tree.NameLen[node];
                if (node == tree.Root || parent < 0 || parent != _parent || _firstPath == null)
                {
                    string full = tree.GetPath(node);
                    _firstPath = node == tree.Root || parent < 0 ? null : full;
                    _firstNameLength = length;
                    _prefix = null;
                    _parent = parent;
                    _writer.Write(Quote(full));
                    return;
                }

                // Successive siblings share the exact prefix (including multi-volume roots).
                if (_prefix == null)
                {
                    _prefix = _firstPath.Substring(0, _firstPath.Length - _firstNameLength);
                    _plainPrefix = _prefix.Length > 0 && _prefix[0] != ' ' &&
                        "=+-@".IndexOf(_prefix[0]) < 0 && _prefix.IndexOfAny(QuotedCharacters) < 0;
                }
                if (_plainPrefix && length > 0)
                {
                    if (_letters.Length < length) _letters = new char[length];
                    var names = _letters;
                    Letters.CopyTo(tree.Names, tree.WideNames, tree.NameStart[node], length, names, 0);
                    int i = names[length - 1] == ' ' ? 0 : length;
                    for (int k = 0; k < i; k++)
                    {
                        char c = names[k];
                        if (c == ',' || c == '"' || c == '\n' || c == '\r') i = 0;
                    }
                    if (i == length)
                    {
                        _writer.Write(_prefix);
                        _writer.Write(names, 0, length);
                        return;
                    }
                }
                _writer.Write(Quote(_prefix + tree.GetName(node)));
            }

            internal void Row(FileTree tree, int node, bool report, bool includeType)
            {
                WritePath(tree, node);
                _writer.Write(',');
                Number(tree.Size[node]);
                _writer.Write(',');
                Number(tree.Alloc[node]);
                _writer.Write(',');
                if (report)
                {
                    Number(tree.IsDir(node) ? tree.Files[node] : 1);
                    _writer.Write(',');
                    Number(tree.Dirs[node]);
                    _writer.Write(',');
                }
                else
                {
                    _writer.Write(CsvTypes[(int)FileTypes.Of(tree, node)]);
                    _writer.Write(',');
                }
                Date(tree.Modified[node]);
                if (report)
                {
                    _writer.Write(',');
                    Number(tree.Recent[node]);
                    if (includeType)
                    {
                        _writer.Write(',');
                        _writer.Write(CsvTypes[(int)FileTypes.Of(tree, node)]);
                    }
                }
                _writer.WriteLine();
            }
        }

        // Format independent stretches of a large CSV concurrently, then append in traversal order.
        // Long paths can fill a block before it has reached its row limit.
        sealed class CsvBatch
        {
            const int RowsPerWorker = 512;
            internal static bool ParallelRows(long rows) => rows >= 4096 && Environment.ProcessorCount >= 2;
            readonly FileTree _tree;
            readonly StreamWriter _output;
            readonly bool _report, _includeType;
            readonly Action<CsvRowWriter, int> _list;
            readonly CancellationToken _stop;
            readonly CsvRowWriter _single;
            readonly int[] _nodes;
            readonly Chunk[] _chunks;
            int _count;

            sealed class Chunk
            {
                // Enough for 512 typical rows without growing a series of temporary arrays.
                public readonly MemoryStream Bytes = new MemoryStream(64 * 1024);
                public readonly StreamWriter Encoder;
                public readonly CsvRowWriter Writer;
                public int Next;

                public Chunk()
                {
                    Encoder = new StreamWriter(Bytes, new UTF8Encoding(false), 4096, true);
                    Writer = new CsvRowWriter(Encoder);
                }
            }
            internal CsvBatch(StreamWriter output, long expected, CancellationToken stop, Action<CsvRowWriter, int> list = null,
                FileTree tree = null, bool report = false, bool includeType = false)
            {
                _list = list;
                _stop = stop;
                _tree = tree;
                _output = output;
                _report = report;
                _includeType = includeType;
                _single = new CsvRowWriter(output);
                if (!ParallelRows(expected)) return;
                int workers = (int)Math.Min(Math.Min(32, Environment.ProcessorCount), (expected + RowsPerWorker - 1) / RowsPerWorker);
                _nodes = new int[workers * RowsPerWorker];
                _chunks = new Chunk[workers];
                output.Flush(); // emit the header and the one UTF-8 BOM before appending encoded blocks
            }

            void Write(CsvRowWriter row, int node)
            {
                if (_list != null) _list(row, node);
                else row.Row(_tree, node, _report, _includeType);
            }

            internal void Add(int node)
            {
                if (_nodes == null)
                {
                    Write(_single, node);
                    return;
                }
                _nodes[_count++] = node;
                if (_count == _nodes.Length) Flush();
            }

            internal void Flush()
            {
                if (_count == 0) return;
                int chunks = Math.Min(_chunks.Length, (_count + 127) / 128);
                int width = (_count + chunks - 1) / chunks;
                Parallel.For(0, chunks, i =>
                {
                    var chunk = _chunks[i] ??= new Chunk();
                    chunk.Bytes.SetLength(0);
                    int end = Math.Min(_count, (i + 1) * width);
                    int next = i * width;
                    while (next < end && chunk.Bytes.Length < 192 * 1024)
                    {
                        Write(chunk.Writer, _nodes[next++]);
                    }
                    chunk.Next = next;
                    chunk.Encoder.Flush();
                });
                for (int i = 0; i < chunks; i++)
                {
                    CheckWriting(_stop);
                    var chunk = _chunks[i];
                    chunk.Bytes.WriteTo(_output.BaseStream);
                    int end = Math.Min(_count, (i + 1) * width);
                    if (chunk.Next == end) continue;
                    // Very long paths can fill a worker's buffer. Stream the rest of its rows
                    // before the next worker's bytes so export memory is independent of tree depth.
                    for (int j = chunk.Next; j < end; j++)
                    {
                        if ((j & 127) == 0) CheckWriting(_stop);
                        Write(_single, _nodes[j]);
                    }
                    _output.Flush();
                }
                _count = 0;
            }
        }
    }
}
