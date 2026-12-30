using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Spacetide.Core.Organize;

namespace Spacetide.Core
{
    /// <summary>One local log per operation. Workers record only completed changes, including the part of a stopped job that ran.</summary>
    internal sealed class FileHistory : IDisposable
    {
        internal const string Deleted = "Deleted permanently", Recycled = "Recycled", Linked = "Hard-linked", LinkedTo = "Symbolic link", Emptied = "Emptied Recycle Bin",
            Restored = "Restored from Recycle Bin", Damaged = "Partly overwritten", Unregistered = "Removed from the registry",
            Created = "Created", Compressed = "Compressed", Decompressed = "Decompressed", Sparsified = "Sparsified", Uninstalled = "Uninstalled";
        // lines about the run as a whole: how long it took, how it deleted, whether it was stopped, and how much it did not do
        const string TookLine = "Took", MethodLine = "Method", StoppedLine = "Stopped", LeftLine = "Left", FreedLine = "Freed";
        readonly string _source;
        readonly Action<string> _reportError;
        readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        readonly object _gate = new object();
        StreamWriter _writer;
        long _lastFlush;
        string _error;
        bool _heldBack;
        static string Folder => AppData.Sub("file-history");

        /// <summary>The run's log and when it began, once something was recorded: what an undo of it needs.</summary>
        internal string LogFile { get; private set; }
        internal DateTime Began { get; private set; }

        /// <summary>How the run deletes, where that is more than deleting: the name of an overwriting method and its passes.  Set before anything is recorded.</summary>
        internal string Method;
        /// <summary>The run was stopped before it was through; how many of its files it did not do.</summary>
        internal bool Stopped;
        internal long Left;
        /// <summary>The space it gave back where the files are still there; below zero for space it took.</summary>
        internal long Freed;
        /// <summary>The Pause of the run: the time it was paused is none it took.</summary>
        internal WorkPause Pause;

        internal FileHistory(string source, Action<string> reportError = null)
        {
            _source = source;
            _reportError = reportError;
        }

        internal void Record(string action, string path, long size = -1, string other = "")
        {
            lock (_gate)
            {
                if (_error != null || _heldBack) return;
                try
                {
                    if (_writer == null)
                    {
                        // nothing of SpaceTide's own goes on a drive while its deleted files are looked for
                        // (AppData.HoldWrites): a run that starts then is left out of the history
                        if (AppData.WritesHeld) { _heldBack = true; return; }
                        Directory.CreateDirectory(Folder);
                        Began = DateTime.UtcNow;
                        string name = Began.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + ".log";
                        LogFile = Path.Combine(Folder, name);
                        _writer = new StreamWriter(new FileStream(LogFile, FileMode.CreateNew, FileAccess.Write, FileShare.Read), Organize.UndoLog.Utf8);
                        _writer.WriteLine(_source);
                        if (Method != null) _writer.WriteLine(MethodLine + "\t" + Method);
                    }
                    // (and when it went to the bin, which tells it from an item of the same name that went another time)
                    _writer.WriteLine(action + "\t" + path + "\t" + size.ToString(CultureInfo.InvariantCulture) + "\t" + other +
                        (action == Recycled ? "\t" + DateTime.UtcNow.ToFileTimeUtc().ToString(CultureInfo.InvariantCulture) : ""));
                    long now = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (now - _lastFlush >= System.Diagnostics.Stopwatch.Frequency / 2)
                    {
                        _writer.Flush();
                        _lastFlush = now;
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { _error = ex.Message; }
            }
        }

        public void Dispose()
        {
            try
            {
                try
                {
                    if (_error == null && _writer != null)
                    {
                        if (Stopped) _writer.WriteLine(StoppedLine + "\t1");
                        if (Left > 0) _writer.WriteLine(LeftLine + "\t" + Left.ToString(CultureInfo.InvariantCulture));
                        if (Freed != 0) _writer.WriteLine(FreedLine + "\t" + Freed.ToString(CultureInfo.InvariantCulture));
                        _writer.WriteLine(TookLine + "\t" + ((long)(Pause?.Without(_clock.Elapsed) ?? _clock.Elapsed).TotalMilliseconds).ToString(CultureInfo.InvariantCulture));
                    }
                }
                finally { _writer?.Dispose(); }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { _error = ex.Message; }
            if (_error != null) _reportError?.Invoke(_error.Trim());
        }

        /// <summary>What one run that removed files, made them or put them back did, for the action log: a delete, a cleanup, duplicates
        /// taken away, files recovered, a new folder. Its items are counted by what became of them.</summary>
        internal sealed class Removal
        {
            internal string Source, File;
            internal int Recycled, Deleted, Linked;
            /// <summary>Files whose contents were being overwritten when it ended: still there, and no longer what they were.</summary>
            internal int Damaged;
            internal string FirstDamaged;
            /// <summary>How it deleted (<see cref="FileHistory.Method"/>); null for as usual.</summary>
            internal string Method;
            internal bool Stopped;
            /// <summary>Files it was given and did not do.</summary>
            internal long Left;
            /// <summary>Files Recover brought back.</summary>
            internal int Recovered;
            internal TimeSpan? Took;
            /// <summary>Items of it put back from the Recycle Bin since (an undo of the run).</summary>
            internal int Restored;
            internal long RestoredBytes;
            internal bool Emptied;
            /// <summary>Items that left the Recycle Bin for good; 0 in a record from before they were counted.</summary>
            internal long EmptiedItems;
            /// <summary>Files and folders that were made.</summary>
            internal int Created;
            /// <summary>Files that are stored in another way now, and in which: one of the actions.</summary>
            internal int Stored;
            internal string Storage;
            internal long Freed;
            /// <summary>The app that was uninstalled.</summary>
            internal string App;
            /// <summary>Entries of the registry that were removed, and the file they were saved to before.</summary>
            internal int Entries;
            internal string Backup;
            internal long Bytes;
            /// <summary>The folder that held all its items, or null when they were on more than one drive (then
            /// <see cref="First"/>).</summary>
            internal string Folder, First;
            internal int Items => Recycled + Deleted + Linked + Recovered + Damaged + Created + Stored;
            /// <summary>The record says nothing of what was done: the disk was full, or power was lost, as it was begun.</summary>
            internal bool Unknown => Items == 0 && !Emptied && Entries == 0 && App == null;
        }

        /// <summary>The log of each run, with when it began.</summary>
        internal static List<(string File, DateTime When)> Logs()
        {
            var logs = new List<(string, DateTime)>();
            if (!Directory.Exists(Folder)) return logs;
            foreach (string file in Directory.EnumerateFiles(Folder, "*.log"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                DateTime when;
                if (name.Length < 23 || !DateTime.TryParseExact(name.Substring(0, 23), "yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out when))
                {
                    try { when = File.GetCreationTimeUtc(file); }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { continue; }
                }
                logs.Add((file, when.ToLocalTime()));
            }
            return logs;
        }

        // A new record can be the length of the one it replaced. FileInfo gets both fields together.
        internal static (long Length, DateTime Written)? Stamp(string file)
        {
            try
            {
                var info = new FileInfo(file);
                return (info.Length, info.LastWriteTimeUtc);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }
        }

        static readonly Dictionary<string, ((long, DateTime) Stamp, Removal Run)> Removals = new Dictionary<string, ((long, DateTime), Removal)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>One run's log summed up, or null when it cannot be read.</summary>
        internal static Removal ReadRemoval(string file, CancellationToken ct)
        {
            if (Stamp(file) is not { } stamp) return null;
            lock (Removals) if (Removals.TryGetValue(file, out var known) && known.Stamp == stamp) return known.Run;
            var run = new Removal { File = file };
            var folder = new CommonFolder();
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = UndoLog.Reader(stream);
                run.Source = reader.ReadLine() ?? "";
                if (run.Source.IndexOf('\0') >= 0) run.Source = "";
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    ct.ThrowIfCancellationRequested();
                    int tab = line.IndexOf('\t');
                    if (tab <= 0) continue;
                    if (line.IndexOf('\0') >= 0) continue;      // (cut off: power was lost while it was written)
                    string action = line.Substring(0, tab);
                    if (action == Emptied || action == Uninstalled)
                    {
                        int name = line.IndexOf('\t', tab + 1), items = -1;
                        if (name > 0) run.Bytes += Math.Max(0, Number(line, name + 1, 0, out items));
                        if (action == Uninstalled) run.App = UndoLog.Read(line.Substring(tab + 1, (name < 0 ? line.Length : name) - tab - 1));
                        else (run.Emptied, run.EmptiedItems) = (true, run.EmptiedItems + (items < 0 ? 0 : Number(line, items + 1, 0, out _)));
                        continue;
                    }
                    if (action == Unregistered)
                    {
                        // (a key counts with all that was in it, where the others have their size)
                        string[] parts = line.Split('\t');
                        run.Entries += parts.Length > 2 && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int went) ? went : 1;
                        if (parts.Length > 3 && parts[3].Length > 0) run.Backup ??= Organize.UndoLog.Read(parts[3]);
                        continue;
                    }
                    if (action == MethodLine) { run.Method = line.Substring(tab + 1); continue; }
                    if (action == StoppedLine) { run.Stopped = true; continue; }
                    if (action == LeftLine) { long.TryParse(line.Substring(tab + 1), NumberStyles.None, CultureInfo.InvariantCulture, out run.Left); continue; }
                    if (action == FreedLine) { long.TryParse(line.Substring(tab + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out run.Freed); continue; }
                    if (action == TookLine)
                    {
                        if (long.TryParse(line.Substring(tab + 1), NumberStyles.None, CultureInfo.InvariantCulture, out long ms) &&
                            ms <= TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond) run.Took = TimeSpan.FromTicks(ms * TimeSpan.TicksPerMillisecond);
                        continue;
                    }
                    // Even the earliest logs ended the name with a tab. Without it the path can be partial.
                    int end = line.IndexOf('\t', tab + 1);
                    if (end <= tab + 1) continue;
                    bool putBack = action == Restored && run.Source != "Recover";
                    if (run.Source == "Recover") run.Recovered++;
                    else if (putBack) run.Restored++;
                    else if (action == Recycled) run.Recycled++;
                    else if (action == Deleted) run.Deleted++;
                    else if (action == Linked || action == LinkedTo) run.Linked++;
                    else if (action == Damaged) run.Damaged++;
                    else if (action == Created) run.Created++;
                    else if (action is Compressed or Decompressed or Sparsified) (run.Stored, run.Storage) = (run.Stored + 1, action);
                    else continue;
                    long size = action == Damaged ? -1 : Number(line, end + 1, -1, out _);
                    if (size > 0)
                    {
                        if (putBack) run.RestoredBytes += size;
                        else run.Bytes += size;
                    }
                    if (putBack) continue;
                    run.First ??= UndoLog.Read(line.Substring(tab + 1, end - tab - 1));
                    if (action == Damaged) run.FirstDamaged ??= UndoLog.Read(line.Substring(tab + 1, end - tab - 1));
                    folder.Add(line, tab + 1, end - tab - 1);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }
            run.Folder = folder.Path is string path ? UndoLog.Read(path) : null;
            lock (Removals) Removals[file] = (stamp, run);
            return run;
        }

        static long Number(string line, int start, long missing, out int end)
        {
            end = line.IndexOf('\t', start);
            return OrganizeRun.ReadNumber(line, start, end < 0 ? line.Length : end, out long value) ? value : missing;
        }

        /// <summary>The items a run moved to the Recycle Bin and that are not back yet (an undo of it), with their sizes and
        /// when each went (a FILETIME; 0 in a log from before that was noted).</summary>
        internal static List<(string Path, long Size, long At)> RecycledItems(string file)
        {
            var items = new List<(string Path, long Size, long At)>();
            var back = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = UndoLog.Reader(stream))
            {
                reader.ReadLine();
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    bool putBack = line.StartsWith(Restored + "\t", StringComparison.Ordinal);
                    if (!putBack && !line.StartsWith(Recycled + "\t", StringComparison.Ordinal)) continue;
                    int start = (putBack ? Restored : Recycled).Length + 1;
                    int end = line.IndexOf('\t', start);
                    if (end <= start || line.IndexOf('\0') >= 0) continue;
                    string path = UndoLog.Read(line.Substring(start, end - start));
                    if (putBack) { back.Add(path); continue; }
                    long size = Number(line, end + 1, -1, out int next);
                    int date = next < 0 ? -1 : line.IndexOf('\t', next + 1);
                    long at = date < 0 ? 0 : Number(line, date + 1, 0, out _);
                    items.Add((path, size, at));
                }
            }
            if (back.Count > 0) items.RemoveAll(i => back.Contains(i.Path));
            return items;
        }

        /// <summary>Adds to a finished run's log the items an undo of it put back from the Recycle Bin: its row then says
        /// so, and they are not put back twice.</summary>
        internal static void NoteRestored(string file, List<(string Path, long Size)> items)
        {
            if (items.Count == 0 || AppData.WritesHeld) return;
            try
            {
                using var writer = new StreamWriter(new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read), Organize.UndoLog.Utf8);
                foreach (var (path, size) in items)
                    writer.WriteLine(Restored + "\t" + path + "\t" + size.ToString(CultureInfo.InvariantCulture) + "\t");
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }
}
