using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Spacetide.Core
{
    // Each run owns its file, including when two copies of SpaceTide scan at the same time.
    internal sealed class ScanHistory : IDisposable
    {
        static string Folder => AppData.Sub("ScanHistory");
        static readonly object ImportLock = new object();
        static string _initialized;
        readonly Stopwatch _clock = Stopwatch.StartNew();
        BinaryWriter _writer;

        // Pane jobs can start while their history opens or imports older scans. A single worker owns the
        // writer from open to close. Awaiting FinishAsync makes the result readable as soon as the job ends.
        internal sealed class BackgroundRun : IDisposable
        {
            readonly TaskCompletionSource<(string Status, string Detail)> _result =
                new TaskCompletionSource<(string, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
            readonly Task _written;

            internal BackgroundRun(string kind, string target)
            {
                _written = Task.Run(async () =>
                {
                    using var run = new ScanHistory(kind, target);
                    var result = await _result.Task.ConfigureAwait(false);
                    if (result.Status != null) run.Finish(result.Status, result.Detail);
                });
            }

            internal Task FinishAsync(string status, string detail)
            {
                _result.TrySetResult((status, detail));
                return _written;
            }

            public void Dispose() => _result.TrySetResult(default);
        }

        internal const string Scheduled = "Scheduled scans";
        const string Lacks = "Unavailable: ";
        internal const string Asked = "Drive or folder scan", Again = "Check saved scan";   // by someone in the window: a new one, one brought up to date

        /// <summary>SpaceTide is closing, or Windows is: what that stops was cut off, nobody stopped it.</summary>
        internal static volatile bool Closing;

        internal ScanHistory(string kind, string target)
        {
            if (App.Unattended && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SPACETIDE_DATA"))) return;
            // nothing of SpaceTide's own goes on a drive while its deleted files are looked for (AppData.HoldWrites)
            if (AppData.WritesHeld) return;
            try
            {
                IncludeSavedScans();
                var start = DateTime.UtcNow;
                string name = start.ToString("yyyyMMddHHmmssfffffff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") +
                    (kind == Scheduled ? "-scheduled.run" : ".run");
                _writer = new BinaryWriter(new FileStream(Path.Combine(Folder, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read));
                _writer.Write(start.Ticks);
                _writer.Write(kind);
                _writer.Write(target ?? "");
                _writer.Flush();
            }
            catch (Exception ex) when (StorageError(ex)) { App.WriteCrash("start scan history", ex); Dispose(); }
        }

        static bool StorageError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException;

        // Earlier versions kept one result per target. Preserve its recorded time before another scan replaces it.
        static void IncludeSavedScans()
        {
            string folder = Folder;
            lock (ImportLock)
            {
                if (folder == _initialized) return;
                Directory.CreateDirectory(folder);
                string marker = Path.Combine(folder, "saved-scans-imported");
                if (!File.Exists(marker))
                {
                    if (Directory.Exists(AppData.Sub("cache")))
                        foreach (var info in ScanCache.List(removeObsolete: false)) ImportSaved(folder, info);
                    using (File.Open(marker, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite)) { }
                }
                _initialized = folder;
            }
        }

        static void ImportSaved(string folder, ScanCache.Info info)
        {
            var stamp = info.ScannedAt.ToUniversalTime();
            string file = Path.Combine(folder, stamp.ToString("yyyyMMddHHmmssfffffff", CultureInfo.InvariantCulture) +
                "-saved-" + Path.GetFileNameWithoutExtension(info.File) + ".run");
            if (File.Exists(file)) return;
            string staging = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var writer = new BinaryWriter(File.Create(staging)))
                {
                    writer.Write(stamp.Ticks);
                    writer.Write("Earlier saved scan");
                    writer.Write(info.Target);
                    writer.Write(info.Elapsed.Ticks);
                    writer.Write("Saved result");
                    writer.Write(Format.ScanName(info.Method) + ". Last saved result for this location.");
                }
                try { File.Move(staging, file); }
                catch (IOException) when (File.Exists(file)) { } // another instance imported it
            }
            finally { File.Delete(staging); }
        }

        internal void Finish(string status, string detail)
        {
            if (_writer == null) return;
            if (Closing && status == "Stopped") status = "Interrupted";
            try
            {
                _writer.Write(_clock.Elapsed.Ticks);
                _writer.Write(status);
                _writer.Write(detail ?? "");
            }
            catch (Exception ex) when (StorageError(ex)) { App.WriteCrash("finish scan history", ex); }
            finally { Dispose(); }
        }

        public void Dispose()
        {
            try { _writer?.Dispose(); }
            catch (Exception ex) when (StorageError(ex)) { App.WriteCrash("save scan history", ex); }
            _writer = null;
        }

        internal static string Summary(FileTree tree)
        {
            var text = new StringBuilder(Format.ScanName(tree.ScanMethod)).Append(". ")
                .AppendFormat("{0:N0} files in {1:N0} folders, {2} on disk", tree.Files[tree.Root], tree.Dirs[tree.Root], Format.Bytes(tree.Alloc[tree.Root]));
            if (tree.DeniedCount > 0) text.AppendFormat(". {0:N0} folders could not be read", tree.DeniedCount);
            var (ways, all, reason) = Ways(tree);
            if ((WhyStandard(tree) ?? reason) is string why) text.AppendLine().Append(why);
            if (tree.MissingParts.Length > 0) text.AppendLine().Append(Lacks).Append(string.Join(", ", tree.MissingParts));
            foreach (var drive in ways)
            {
                text.AppendLine().Append(drive.Drive).Append("  ").Append(Format.Duration(drive.Elapsed));
                if (all != null) continue;
                text.Append("  ").Append(drive.Way);
                if (drive.Why != null) text.Append(". ").Append(drive.Why);
            }
            foreach (string note in tree.Notes)
            {
                // (a drive, two spaces and a sentence: how the log takes a line apart to put it into the reader's language)
                int quick = note.IndexOf(" checked against the change journal", StringComparison.Ordinal), full = note.IndexOf(" read in full: ", StringComparison.Ordinal);
                if (quick < 0 && full < 0) continue;
                text.AppendLine();
                if (tree.IsSet) text.Append(note, 0, quick >= 0 ? quick : full).Append("  ");
                text.Append(quick >= 0 ? "Only what had changed was read." : Scanning.ScanEngine.WhyFull(note.Substring(full + 15).TrimEnd('.')));
            }
            return text.ToString();
        }

        /// <summary>The line that says what a refresh found, before the <see cref="Summary"/>.</summary>
        internal static string Found(FileTree tree, bool unchanged) =>
            unchanged ? "No changes found." + Environment.NewLine
            : tree.RefreshFolders == 0 ? "" : tree.RefreshFolders.ToString("N0") + (tree.RefreshFolders == 1 ? " folder" : " folders") + " had changed." + Environment.NewLine;

        /// <summary>How each drive of a set was read and, for a standard scan, why.  Where it is the same for all of them,
        /// that is given once: <c>All</c> and <c>WhyAll</c>.</summary>
        internal static ((string Drive, TimeSpan Elapsed, string Way, string Why)[] Drives, string All, string WhyAll) Ways(FileTree tree)
        {
            var drives = (tree.DriveTimes ?? Array.Empty<(string Drive, TimeSpan Elapsed)>()).Select(drive =>
            {
                FileTree.DriveFacts facts = null;
                tree.FactsByDrive?.TryGetValue(drive.Drive, out facts);
                var names = (facts?.Methods ?? Array.Empty<string>()).Select(Format.ScanName).Distinct().ToArray();
                string way = Format.ScanName(names.Length > 1 ? Scanning.ScanEngine.MixedMethod : names.Length == 1 ? facts.Methods[0] : tree.ScanMethod);
                return (drive.Drive, drive.Elapsed, Way: way, Why: way == "Fast scan" ? null : facts?.WhyStandard);
            }).ToArray();
            return drives.Length > 0 && drives.All(drive => drive.Way == drives[0].Way && drive.Why == drives[0].Why) ? (drives, drives[0].Way, drives[0].Why)
                : (drives, drives.Length == 0 ? Format.ScanName(tree.ScanMethod) : null, null);
        }

        /// <summary>Why one location was read by a standard scan, where Fast scan reads such drives.</summary>
        static string WhyStandard(FileTree tree)
        {
            if (tree.IsSet) return null;
            if (tree.WhyStandard != null) return tree.WhyStandard;
            if (Scanning.ScanEngine.FastScanFailed(tree))
            {
                string note = tree.Notes.FirstOrDefault(n => n.Contains("Fast ") && n.Contains(" failed (") && n.Contains("); used "));
                int from = note?.IndexOf(" failed (", StringComparison.Ordinal) + 9 ?? 0;
                return Scanning.ScanEngine.FailedReason.TrimEnd(':', ' ') + (note == null ? "" : ": " + note.Substring(from, note.LastIndexOf("); used ", StringComparison.Ordinal) - from));
            }
            if (tree.FileSystem != "NTFS" || Format.ScanName(tree.ScanMethod) != "Standard scan") return null;
            return !ScanSet.IsDriveRoot(tree.RootPath) ? Scanning.ScanEngine.FolderReason
                : Elevation.IsAdministrator ? null : Scanning.ScanEngine.NeedsAdministrator;
        }

        internal sealed class Entry
        {
            public DateTime Start;
            public TimeSpan? Duration;
            public string Kind, Target, Status, Detail;

            /// <summary>The drives and folders of it that its results do not have.</summary>
            internal string[] Missing => Detail?.Split('\n').FirstOrDefault(line => line.StartsWith(Lacks, StringComparison.Ordinal)) is string line
                ? line.Substring(Lacks.Length).Trim().Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
        }

        static void ReadEntry(BinaryReader reader, Entry entry, bool importing = false)
        {
            entry.Start = new DateTime(reader.ReadInt64(), DateTimeKind.Utc).ToLocalTime();
            entry.Kind = reader.ReadString();
            entry.Target = reader.ReadString();
            if (importing && reader.BaseStream.Position == reader.BaseStream.Length) return; // stopped after the start record
            var duration = TimeSpan.FromTicks(reader.ReadInt64());
            string status = reader.ReadString();
            entry.Detail = reader.ReadString();
            entry.Duration = duration;
            entry.Status = status;
        }

        // The name identifies one run, even when two copies scanned the same drive at the same time.
        internal static bool ValidForImport(Stream stream, string name)
        {
            using var reader = new BinaryReader(stream, new UTF8Encoding(false, true), true);
            var entry = new Entry();
            ReadEntry(reader, entry, importing: true);
            if (string.IsNullOrEmpty(entry.Kind) || entry.Duration < TimeSpan.Zero || stream.Position != stream.Length) return false;
            string prefix = entry.Start.ToUniversalTime().ToString("yyyyMMddHHmmssfffffff", CultureInfo.InvariantCulture);
            if (entry.Kind == "Earlier saved scan")
                return new[] { ScanSet.FileKey(entry.Target), ScanSet.ShortKey(entry.Target) }
                    .Any(key => name.Equals(prefix + "-saved-" + key + ".run", StringComparison.OrdinalIgnoreCase));
            string suffix = entry.Kind == Scheduled ? "-scheduled.run" : ".run";
            return name.Length == prefix.Length + 33 + suffix.Length && name.StartsWith(prefix + "-", StringComparison.Ordinal) &&
                name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && Guid.TryParseExact(name.Substring(prefix.Length + 1, 32), "N", out _);
        }

        internal static List<Entry> Read(int skip, int take, bool scheduledOnly = false)
        {
            IncludeSavedScans();
            var files = Directory.EnumerateFiles(Folder, scheduledOnly ? "*-scheduled.run" : "*.run").OrderByDescending(s => s, StringComparer.Ordinal).Skip(skip).Take(take).ToArray();
            var rows = new Entry[files.Length];
            Parallel.For(0, files.Length, i => rows[i] = ReadFile(files[i]));
            return rows.Where(row => row != null).ToList();
        }

        static Entry ReadFile(string path)
        {
            bool running = false;
            FileStream Open()
            {
                try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
                catch (IOException) { running = true; return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); }
            }
            // One record that cannot be opened or read must not take the others with it. Its name has its time.
            var entry = new Entry();
            bool open = false;
            try
            {
                using var stream = Open();
                open = true;
                using var reader = new BinaryReader(stream);
                ReadEntry(reader, entry);
                return entry;
            }
            catch (EndOfStreamException)
            {
                entry.Status = running ? "Running" : "Interrupted";
            }
            catch (FileNotFoundException) { return null; }   // deleted just now
            catch (Exception ex) when (StorageError(ex) || ex is FormatException || ex is ArgumentOutOfRangeException)
            { entry.Status = "Unreadable"; entry.Detail = open ? "This history record is damaged." : ex.Message; }
            string name = Path.GetFileName(path);
            if (name.Length > 21 && DateTime.TryParseExact(name.Substring(0, 21), "yyyyMMddHHmmssfffffff", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var start)) entry.Start = start;
            return entry;
        }
    }
}
