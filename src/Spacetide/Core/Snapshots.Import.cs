using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace Spacetide.Core
{
    public static partial class Snapshots
    {
        // Reuse the last verified base on each side without trusting or evicting the viewer's cache.
        sealed class ImportChain
        {
            internal Info Previous;
            internal State State;
        }

        // Only at the user's request, from a Data folder they recognize as this PC's. These formats
        // identify scans and paths, not machines. Never read the other copy's settings, cache or index.
        internal static (int Snapshots, int Runs, int Duplicates, int Skipped) ImportHistory(string source, CancellationToken cancel = default)
        {
            cancel.ThrowIfCancellationRequested();
            string from = LocalFolder(source), to = LocalFolder(AppData.Dir);
            if ((from + "\\").StartsWith(to + "\\", StringComparison.OrdinalIgnoreCase) ||
                (to + "\\").StartsWith(from + "\\", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a separate data folder.");
            string snapshots = Path.Combine(from, "snapshots"), runs = Path.Combine(from, "ScanHistory");
            CheckFolder(snapshots);
            CheckFolder(runs);
            if (!Directory.Exists(snapshots) && !Directory.Exists(runs))
                throw new IOException("Choose a SpaceTide data folder containing snapshots or scan history.");
            CheckFolder(Path.Combine(to, "snapshots"));
            CheckFolder(Path.Combine(to, "ScanHistory"));
            CheckWrites();
            int added = 0, records = 0, duplicates = 0, skipped = 0;
            if (Directory.Exists(snapshots))
                foreach (var folder in new DirectoryInfo(snapshots).EnumerateDirectories())
                {
                    cancel.ThrowIfCancellationRequested();
                    if ((folder.Attributes & FileAttributes.ReparsePoint) != 0 ||
                        folder.Name.Any(c => c != '_' && !char.IsLetterOrDigit(c))) { skipped++; continue; }
                    string target = Path.Combine(to, "snapshots", folder.Name);
                    using var guard = new RootLock(target);
                    CheckFolder(target);
                    // A private index populated only with verified bases. A dangling or damaged delta
                    // must never silently acquire a similarly named base in the destination.
                    var verified = new DirIndex(folder.FullName);
                    var copied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var known = new HashSet<(string Root, DateTime Taken, long Used, long Alloc, int Files, ulong Hash)>();
                    var existing = new DirIndex(target);
                    var sourceChain = new ImportChain();
                    var localChain = new ImportChain();
                    if (Directory.Exists(target))
                        foreach (var h in Headers(new DirectoryInfo(target), false)) existing.Put(h);
                    var byTime = existing.ByName.Values.ToLookup(i => i.Taken);
                    foreach (var h in Headers(folder, true).OrderBy(i => i.Taken))
                    {
                        cancel.ThrowIfCancellationRequested();
                        using var input = OpenSource(h.File);
                        if (input == null || input.Length != h.Bytes || File.GetLastWriteTimeUtc(h.File).Ticks != h.Stamp || verified.Get(h.Name) != null ||
                            (!h.IsKeyframe && !SameRoot(verified.Get(h.Base)?.RootPath, h.RootPath)))
                        { skipped++; continue; }
                        verified.Put(h);
                        State state;
                        try { state = LoadState(verified, h.Name, sourceChain); }
                        catch (InvalidDataException) { verified.Remove(h.Name); skipped++; continue; }
                        // An intact header on a truncated local file isn't a usable copy.
                        bool Matches(Info i)
                        {
                            if (!SameRoot(i.RootPath, h.RootPath) || i.UsedBytes != h.UsedBytes || i.TotalAlloc != h.TotalAlloc ||
                                i.Files != h.Files || (i.Version >= 2 && i.Hash != state.Hash)) return false;
                            try { return LoadState(existing, i.Name, localChain).Hash == state.Hash; }
                            catch (InvalidDataException) { return false; }
                        }
                        if (!known.Add((h.RootPath.TrimEnd('\\').ToUpperInvariant(), h.Taken, h.UsedBytes, h.TotalAlloc, h.Files, state.Hash))
                            || byTime[h.Taken].Any(Matches)) { duplicates++; continue; }

                        string name = h.Taken.ToString(NameFormat, CultureInfo.InvariantCulture) + ".snap";
                        bool Taken() => File.Exists(Path.Combine(target, name)) || Directory.Exists(Path.Combine(target, name));
                        if (Taken()) name = h.Taken.ToString(NameFormat + "-fffffff", CultureInfo.InvariantCulture) + ".snap";
                        if (Taken()) name = Guid.NewGuid().ToString("N") + ".snap";
                        if (h.IsKeyframe || copied.Contains(h.Base)) Add(target, name, input.CopyTo);
                        else
                        {
                            // A base was already present or had to be renamed. Break the chain here
                            // instead of pointing the new delta at a file we didn't write.
                            var key = h.Clone();
                            var encoded = Encode(null, state);
                            key.IsKeyframe = true;
                            key.Base = "";
                            key.BaseHash = 0;
                            key.RawLength = encoded.Raw;
                            Add(target, name, output => WriteContents(output, key, encoded.Body));
                        }
                        if (name.Equals(h.Name, StringComparison.OrdinalIgnoreCase)) copied.Add(name);
                        added++;
                    }
                    // What changed file by file goes by the times of the scans, whatever their files are called.
                    foreach (var file in folder.EnumerateFiles("*" + StepEnding))
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (!(Named(file.FullName) is Step step) || File.Exists(Path.Combine(target, file.Name))) continue;
                        using var input = OpenSource(file.FullName);
                        if (input == null) continue;
                        try { Read(step); }
                        catch (Exception ex) when (Unreadable(ex)) { continue; }
                        Add(target, file.Name, input.CopyTo);
                    }
                }
            var compare = new Duplicates.DuplicateFinder.CopyVerifier();
            if (Directory.Exists(runs))
                foreach (var file in new DirectoryInfo(runs).EnumerateFiles("*.run"))
                {
                    cancel.ThrowIfCancellationRequested();
                    using var input = OpenSource(file.FullName);
                    try
                    {
                        if (input == null || !ScanHistory.ValidForImport(input, file.Name)) { skipped++; continue; }
                        input.Position = 0;
                    }
                    catch (Exception ex) when (Unreadable(ex)) { skipped++; continue; }
                    string target = Path.Combine(to, "ScanHistory");
                    string path = Path.Combine(target, file.Name);
                    if (File.Exists(path))
                    {
                        using var record = OpenSource(path);
                        if (record != null && compare.EqualContents(input, record, cancel)) duplicates++;
                        else skipped++;
                        continue;
                    }
                    Add(target, file.Name, input.CopyTo);
                    records++;
                }
            return (added, records, duplicates, skipped);

            IEnumerable<Info> Headers(DirectoryInfo folder, bool countBad)
            {
                foreach (var file in folder.EnumerateFiles("*.snap"))
                {
                    cancel.ThrowIfCancellationRequested();
                    var h = (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                        file.Name.EndsWith(".snap", StringComparison.OrdinalIgnoreCase) ? ReadHeader(file.FullName) : null;
                    if (h == null || h.Folders < 0 || h.Files < 0 || string.IsNullOrEmpty(h.RootPath) ||
                        (!folder.Name.Equals(KeyFor(h.RootPath), StringComparison.OrdinalIgnoreCase) &&
                         !folder.Name.Equals(ScanSet.ShortKey(h.RootPath), StringComparison.OrdinalIgnoreCase)))
                    { if (countBad) skipped++; continue; }
                    h.Name = file.Name;
                    h.File = file.FullName;
                    h.Bytes = file.Length;
                    h.Stamp = file.LastWriteTimeUtc.Ticks;
                    yield return h;
                }
            }

            static bool Unreadable(Exception ex) => ex is IOException || ex is InvalidDataException ||
                ex is UnauthorizedAccessException || ex is FormatException || ex is ArgumentException || ex is OverflowException;

            static FileStream OpenSource(string path)
            {
                try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ? null : File.OpenRead(path); }
                catch (Exception ex) when (Unreadable(ex)) { return null; }
            }

            static string LocalFolder(string path)
            {
                string full = Path.GetFullPath(path);
                string root = Path.GetPathRoot(full);
                if (root.Length != 3 || full.Length == root.Length || !(new DriveInfo(root).DriveType is DriveType.Fixed or DriveType.Removable))
                    throw new IOException("Choose a folder on a local drive.");
                return full.TrimEnd('\\');
            }

            static void CheckFolder(string path)
            {
                string parent = Path.GetDirectoryName(path);
                if (parent != null) CheckFolder(parent);
                try
                {
                    if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != FileAttributes.Directory)
                        throw new IOException("The history folder or one of its parents is a link or a file.");
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }

            void CheckWrites()
            {
                cancel.ThrowIfCancellationRequested();
                if (AppData.IsHeld(to)) throw new IOException("Wait for file recovery on the data drive to finish.");
            }

            // Publish one complete file at a time. No replacement, pruning or index writes. The normal
            // history listing picks up new files, even if the user stopped partway through an import.
            void Add(string folder, string name, Action<Stream> write)
            {
                CheckWrites();
                CheckFolder(folder);
                Directory.CreateDirectory(folder);
                string tmp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
                var output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                try
                {
                    using (output) { write(output); output.Flush(true); }
                    CheckWrites();
                    File.Move(tmp, Path.Combine(folder, name));
                }
                catch { File.Delete(tmp); throw; }
            }
        }
    }
}
