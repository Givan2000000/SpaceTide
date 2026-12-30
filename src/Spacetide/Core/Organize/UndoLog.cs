using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Spacetide.Core.Organize
{
    /// <summary>
    /// The undo record of a run that is under way: its title, what kind of run it is, then a line for each item. A line
    /// reaches Windows before the next item is touched. One that cannot be written (the drive is full) leaves the record
    /// as it was before it: the item it was about is put back, and the run ends there, with a record Undo can use of all
    /// that was done.
    /// </summary>
    internal sealed class UndoLog : IDisposable
    {
        /// <summary>A line could not be written.</summary>
        internal sealed class NotWritten : IOException
        {
            internal NotWritten(string why) : base(string.Format(Ended, why.Trim())) { }
        }

        internal const string Ended = "the Undo record could not be saved, so the run was stopped: {0}";
        internal const string NoWayBack = "done, but it cannot be undone: {0}";

        // The line under the title: the title is in the reader's language and does not tell.
        internal const string Renames = "#kind rename", Moves = "#kind move";
        // The last lines of a run that did not do all it was asked for.  (Undo passes over what begins with #.)
        internal const string Stopped = "#stopped", Left = "#left ";
        // How long it took, in milliseconds, where that is less than until its last line was written: it was paused.
        internal const string Took = "#took ";

#if TESTS
        /// <summary>For the tests: how many more lines can be written, as on a drive that fills up; below 0: any number.</summary>
        internal static int RoomForTests = -1;
#endif

        /// <summary>
        /// How a record is written. A name cut to a length by another program can end in half an emoji, which UTF-8 has no
        /// bytes for: it is written as &lt;D83D&gt;, which no name can hold. As a question mark it would come back as another name.
        /// </summary>
        internal static readonly Encoding Utf8 = Utf8WithHalves();

        static Encoding Utf8WithHalves()
        {
            var utf8 = (Encoding)new UTF8Encoding(false).Clone();
            utf8.EncoderFallback = new HalfPairs();
            return utf8;
        }

        // Keep short runs cheap. On long records this keeps most lines within one read.
        internal static StreamReader Reader(FileStream stream) =>
            new StreamReader(stream, Encoding.UTF8, true, stream.Length >= 16384 ? 16384 : 1024);

        /// <summary>A line of a record with the names as they were.</summary>
        internal static string Read(string line)
        {
            for (int at = line.IndexOf('<'); at >= 0 && at + 5 < line.Length; at = line.IndexOf('<', at + 1))
                if (line[at + 5] == '>' && ushort.TryParse(line.Substring(at + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort half) &&
                    char.IsSurrogate((char)half))
                    line = line.Substring(0, at) + (char)half + line.Substring(at + 6);
            return line;
        }

        sealed class HalfPairs : EncoderFallback
        {
            public override int MaxCharCount => 6;
            public override EncoderFallbackBuffer CreateFallbackBuffer() => new Buffer();

            sealed class Buffer : EncoderFallbackBuffer
            {
                string _text = "";
                int _at;
                public override int Remaining => _text.Length - _at;
                public override bool Fallback(char half, int index)
                {
                    (_text, _at) = ("<" + ((int)half).ToString("X4", CultureInfo.InvariantCulture) + ">", 0);
                    return true;
                }
                public override bool Fallback(char high, char low, int index) => false;   // (a whole pair has its bytes)
                public override char GetNextChar() => _at < _text.Length ? _text[_at++] : '\0';
                public override bool MovePrevious() => _at > 0 && _at-- > 0;
                public override void Reset() => (_text, _at) = ("", 0);
            }
        }

        readonly string _path;
        readonly FileStream _file;
        readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        readonly TimeSpan _held = WorkPause.Current?.Held ?? default;
        long _length;
        bool _any, _closed;

        internal UndoLog(string title, string kind)
        {
            Directory.CreateDirectory(OrganizeRun.LogFolder);
            _path = OrganizeRun.NewLogFile(DateTime.Now);
            _file = new FileStream(_path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1);   // no buffer of its own
            try
            {
                byte[] head = Utf8.GetBytes("# " + title.Replace('\n', ' ') + "\r\n" + kind + "\r\n");
                _file.Write(head, 0, head.Length);
                _length = head.Length;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal string FilePath => _path;

        internal void Write(string line)
        {
            byte[] data = Utf8.GetBytes(line + "\r\n");
            Write(data, data.Length);
        }

        internal void Write(byte[] line, int count)
        {
            try
            {
#if TESTS
                if (RoomForTests >= 0 && RoomForTests-- == 0)
                {
                    RoomForTests = 0;
                    _file.Write(line, 0, count / 2);
                    throw new IOException("There is not enough space on the disk.");
                }
#endif
                _file.Write(line, 0, count);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // none of the line stays: Undo must not meet half a path
                try
                {
                    _file.Seek(_length, SeekOrigin.Begin);
                    _file.SetLength(_length);
                }
                catch (IOException) { }
                throw new NotWritten(ex.Message);
            }
            _length += count;
            _any = true;
        }

        /// <summary>Closes the record: its file, or null when nothing was done.</summary>
        /// <param name="left">How many items it was asked for and did not do.</param>
        internal string Finish(bool stopped = false, int left = 0)
        {
            if (_any)
                try
                {
                    if (stopped) Write(Stopped);
                    if (left > 0) Write(Left + left.ToString(CultureInfo.InvariantCulture));
                    if (WorkPause.Current is WorkPause pause && pause.Held > _held)
                        Write(Took + ((long)pause.Without(_clock.Elapsed, _held).TotalMilliseconds).ToString(CultureInfo.InvariantCulture));
                }
                catch (NotWritten) { }   // (everything that was done is in it)
            Dispose();
            if (!_any) return null;
            OrganizeRun.TrimHistory();
            return _path;
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            _file.Dispose();
            if (_any) return;
            try { File.Delete(_path); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }
}
