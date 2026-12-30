using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Spacetide.Core.Copy
{
    /// <summary>
    /// What each copy and move did, one line a run, the newest last, in copies.log in the data folder.  The Copy / Move
    /// page, the Explorer window and Paste all add to it, and Settings shows it beside the rename and move runs.  A line
    /// is written once, when the run ends, in one request to a file opened only to add to its end, so lines from
    /// programs that end at the same moment never mix.  Nothing is written per file, and nothing at all while Recover
    /// searches the data folder's drive.  A history that cannot be written never fails a copy.
    /// </summary>
    internal static class CopyHistory
    {
        internal const string FileName = "copies.log";
        // Zero means all runs. A positive limit keeps either whole records or
        // the newest whole records that fit in the selected number of MiB.
        internal readonly struct Limit
        {
            internal readonly int Value;
            internal readonly bool BySize;
            internal Limit(int value, bool bySize = false)
            {
                Value = Math.Max(0, value);
                BySize = Value > 0 && bySize;
            }
        }

        internal static Func<Limit> ReadLimit;
        const uint FILE_APPEND_DATA = 0x4, SYNCHRONIZE = 0x100000, OPEN_ALWAYS = 4;

        internal static string FilePath => AppData.Sub(FileName);

        /// <summary>Copied on the Files page out of an archive, or from or to a server.</summary>
        internal const string Archive = "archive", Server = "server";
        internal const string Temporary = "SpaceTide-ZIP-";

        // A file made for a paste into a protected folder has no original on a drive.
        // The helper can run under another account, with a different temporary folder.
        internal static string SourceOf(string path)
        {
            // The program itself supplied the spelling. A normal paste need not load collation tables.
            int at = path.IndexOf("\\" + Temporary, StringComparison.Ordinal);
            if (at < 0) return path;
            int start = at + 1 + Temporary.Length, dash = path.IndexOf('-', start);
            if (dash <= start || !int.TryParse(path.Substring(start, dash - start), out _) || dash + 9 >= path.Length ||
                path[dash + 9] != '\\' || !uint.TryParse(path.Substring(dash + 1, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) return path;
            int end = path.IndexOf('\\', dash + 10);
            return end > dash + 10 && int.TryParse(path.Substring(dash + 10, end - dash - 10), out _) ? "" : path;
        }

        /// <summary>One run as the history keeps it.</summary>
        internal sealed class Entry
        {
            internal DateTime When;
            internal bool Move, Verified, Stopped, SkippedMoveFlush, UndoDisabled;
            /// <summary>page (Copy / Move), explorer (the app's Explorer window), paste (Paste in File Explorer) or
            /// handed (a file manager's copy handler); explore and commander for files pasted or dropped on those pages;
            /// <see cref="Archive"/> and <see cref="Server"/>.</summary>
            internal string Origin = "";
            internal long Files, Folders, Bytes, Failed, Skipped, Kept, Replaced, Items;
            internal TimeSpan Took;
            /// <summary>Where the items went, and the first of them ("" for files another program gave, which were on no drive).</summary>
            internal string Target = "", Source = "", UndoKey;
            /// <summary>From drive to drive: how long it took says how fast those are.</summary>
            internal bool Timed => Source.Length > 0 && Origin != Archive && Origin != Server;
        }

        /// <summary>Adds the run that has just ended.  <paramref name="replaced"/>: files that were there and gave way.</summary>
        internal static void Record(CopyResult r, IReadOnlyList<string> sources, string target, string origin, long replaced, TimeSpan took)
        {
            if (r == null || sources == null || sources.Count == 0 || string.IsNullOrEmpty(target)) return;
            try
            {
                bool move = r.Move;
                string line = string.Join("\t", new[]
                {
                    // Store UTC so that a short-lived paste need not load time zone data.
                    "2", DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture), move ? "m" : "c", Field(origin),
                    (r.Verified && r.Files > 0 ? "v" : "") +   // (what moves within a drive is not copied)
                    (r.Stopped ? "s" : "") + (r.SkippedMoveFlush ? "f" : "") + (r.UndoDisabled ? "u" : ""),
                    N(move ? r.Moved + r.Removed : r.Files), N(move ? r.FoldersMoved : r.FoldersMade), N(r.Bytes),
                    N((long)Math.Max(0, took.TotalMilliseconds)), N(r.Failed), N(r.Skipped), N(r.Kept), N(replaced), N(sources.Count),
                    Field(target), Field(origin == "handed" && !move ? SourceOf(sources[0]) : sources[0]),
                }) + (r.UndoKey == null ? "" : "\t" + r.UndoKey) + "\r\n";
                Update(new UTF8Encoding(false).GetBytes(line));
            }
            catch { }
        }

        /// <summary>The files that were there and were replaced: those the plan let give way and the run did copy or move.</summary>
        internal static long Replaced(CopyPlan done)
        {
            if (done == null || done.Replaced == done.Again || done.Clash == CopyClash.KeepBoth) return 0;
            long count = 0;
            foreach (var part in done.Parts)
                for (int i = 0; i < part.Count; i++)
                    if ((part.Flags[i] & (CopyPlan.There | CopyPlan.Leave | CopyPlan.KeepPair | CopyPlan.Mine)) == CopyPlan.There &&
                        (part.Result[i] == CopyPlan.Copied || part.Result[i] == CopyPlan.Moved)) count++;
            return count;
        }

        static string N(long value) => Math.Max(0, value).ToString(CultureInfo.InvariantCulture);

        // (a name with a tab or a line break in it, which Windows itself does not make, cannot break the line)
        static string Field(string text) => (text ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

        internal static ulong PathHash(string path)
        {
            ulong hash = 14695981039346656037UL;
            // Match the desktop mutex exactly. Keep Unicode casing over the whole string,
            // including surrogate pairs, when the history path contains non-ASCII characters.
            bool ascii = true;
            foreach (char c in path)
                if (c > 127) { ascii = false; break; }
            foreach (char c in ascii ? path : path.ToUpperInvariant())
            {
                int upper = ascii && c >= 'a' && c <= 'z' ? c - ('a' - 'A') : c;
                hash = unchecked((hash ^ (uint)upper) * 1099511628211UL);
            }
            return hash;
        }

        // Coordinate the desktop and each short-lived Paste. An append between taking
        // the snapshot and replacing the log would otherwise disappear. No lock per file.
        static bool Update(byte[] line)
        {
            string path = FilePath;
            ulong hash = PathHash(path);
            using var writer = Elevation.SharedLock(true, @"Global\Spacetide.Copies." + hash.ToString("x16", CultureInfo.InvariantCulture), out bool owned);
            if (!owned)
            {
                try { if (!writer.WaitOne(2000)) return false; }
                catch (AbandonedMutexException) { }   // the waiting thread owns it now
            }
            try
            {
                if (AppData.IsHeld(path)) return false;
                if (line != null && !Append(path, line)) return false;
                var limit = ReadLimit?.Invoke() ?? default;
                return limit.Value == 0 || TrimLocked(path, limit);
            }
            finally { writer.ReleaseMutex(); }
        }

        static unsafe bool Append(string path, byte[] bytes)
        {
            SafeFileHandle file = Open(path);
            if (file.IsInvalid)
            {
                file.Dispose();
                Directory.CreateDirectory(AppData.Dir);
                file = Open(path);
            }
            using (file)
            {
                if (file.IsInvalid) return false;
                fixed (byte* p = bytes)
                    return WriteFile(file, p, (uint)bytes.Length, out uint written, IntPtr.Zero) && written == bytes.Length;
            }
        }

        // Opened only to add to the end: Windows puts each request after everything before it.
        static SafeFileHandle Open(string path) => Native.CreateFileW(path, FILE_APPEND_DATA | SYNCHRONIZE,
            Native.FILE_SHARE_ALL, IntPtr.Zero, OPEN_ALWAYS, 0, IntPtr.Zero);

        /// <summary>Every run kept, the newest first.  A line this version cannot read is left out.</summary>
        internal static List<Entry> Read()
        {
            var runs = new List<Entry>();
            try
            {
                using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, new UTF8Encoding(false));
                for (string line; (line = reader.ReadLine()) != null;)
                    if (Parse(line) is Entry run) runs.Add(run);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            runs.Reverse();
            return runs;
        }

        internal static Entry Parse(string line)
        {
            string[] p = line.Split('\t');
            if (p.Length < 16 || (p[0] != "1" && p[0] != "2") ||
                !long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) || ticks <= 0 || ticks > DateTime.MaxValue.Ticks)
                return null;
            var n = new long[9];
            for (int i = 0; i < n.Length; i++)
                if (!long.TryParse(p[5 + i], NumberStyles.None, CultureInfo.InvariantCulture, out n[i])) return null;
            if (n[3] > TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond) return null;
            return new Entry
            {
                When = p[0] == "1" ? new DateTime(ticks, DateTimeKind.Local) : new DateTime(ticks, DateTimeKind.Utc).ToLocalTime(),
                Move = p[2] == "m", Origin = p[3],
                Verified = p[4].IndexOf('v') >= 0, Stopped = p[4].IndexOf('s') >= 0,
                SkippedMoveFlush = p[4].IndexOf('f') >= 0, UndoDisabled = p[2] == "m" && p[4].IndexOf('u') >= 0,
                Files = n[0], Folders = n[1], Bytes = n[2], Took = TimeSpan.FromTicks(n[3] * TimeSpan.TicksPerMillisecond), Failed = n[4], Skipped = n[5],
                Kept = n[6], Replaced = n[7], Items = n[8], Target = p[14], Source = p[15],
                UndoKey = p.Length > 16 && p[2] == "m" ? p[16] : null,
            };
        }

#if !NATIVE_PASTE
        /// <summary>What the log takes.</summary>
        internal static long Bytes()
        {
            try { return new FileInfo(FilePath) is { Exists: true } log ? log.Length : 0; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return 0; }
        }
#endif

        /// <summary>Apply the saved preference under the same lock as appends.</summary>
        internal static bool Trim()
        {
            try { return Update(null); }
            catch (DecoderFallbackException) { return false; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // Read the tail in blocks. Newlines are single bytes in UTF-8, so neither the
        // kept names nor unknown future records need decoding and encoding again.
        static long Tail(FileStream stream, byte[] block, Limit limit)
        {
            if (limit.BySize)
            {
                long cut = stream.Length - ((long)limit.Value << 20);
                if (cut <= 0) return 0;
                // Include a record that starts exactly at the boundary. A byte
                // within a multi-byte UTF-8 character can never be a newline.
                stream.Position = cut - 1;
                for (int n; (n = stream.Read(block, 0, block.Length)) != 0;)
                {
                    int newline = Array.IndexOf(block, (byte)'\n', 0, n);
                    if (newline >= 0) return stream.Position - n + newline + 1;
                }
                return 0;
            }
            int count = 0;
            bool text = false;
            for (long end = stream.Length; end > 0;)
            {
                int n = (int)Math.Min(block.Length, end);
                end -= n;
                stream.Position = end;
                for (int read = 0; read < n;)
                {
                    int got = stream.Read(block, read, n - read);
                    if (got == 0) throw new EndOfStreamException();
                    read += got;
                }
                for (int i = n - 1; i >= 0; i--)
                {
                    if (block[i] != '\r' && block[i] != '\n') { text = true; continue; }
                    if (text && ++count == limit.Value) return end + i + 1;
                    text = false;
                }
            }
            return 0;
        }

#if TESTS
        internal static Action BeforeReplaceForTests;
#endif
        static bool TrimLocked(string path, Limit limit)
        {
            FileStream input;
            try { input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
            catch (FileNotFoundException) { return true; }
            catch (DirectoryNotFoundException) { return true; }

            string tmp = null;
            try
            {
                using (input)
                {
                    if (limit.BySize && input.Length <= ((long)limit.Value << 20)) return true;
                    var block = new byte[64 * 1024];
                    long start = Tail(input, block, limit);
                    if (start == 0) return true;
                    if (start >= input.Length) return false; // never replace a log with an empty file
                    if (AppData.IsHeld(path)) return false;
                    input.Position = start;
                    string name = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    using var output = new FileStream(name, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    tmp = name;
                    for (int n; (n = input.Read(block, 0, block.Length)) != 0;) output.Write(block, 0, n);
                    output.Flush(true);
                }
#if TESTS
                BeforeReplaceForTests?.Invoke();
#endif
                // A long-running paste must not prune using a superseded preference.
                var current = ReadLimit?.Invoke() ?? default;
                if (current.Value != limit.Value || current.BySize != limit.BySize) return false;
                if (AppData.IsHeld(path) || !MoveFileExW(tmp, path, 1 | 8)) return false;
                tmp = null;
                return true;
            }
            finally { if (tmp != null) File.Delete(tmp); }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern unsafe bool WriteFile(SafeFileHandle file, byte* buffer, uint bytes, out uint written, IntPtr overlapped);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileExW(string existing, string replacement, uint flags);
    }
}
