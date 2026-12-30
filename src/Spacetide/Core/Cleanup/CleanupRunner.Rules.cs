using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core.Duplicates;

namespace Spacetide.Core.Cleanup
{
    // The files that a rule of a cleaning list names: listed first, shown, and then exactly these removed.
    public static unsafe partial class CleanupRunner
    {
        /// <summary>
        /// The folders that several places of a run name, each read once for all of them: the rules for a browser go through its
        /// whole profile again and again, every time for other names.  What was read is let go with its last use.
        /// </summary>
        internal sealed class SharedFolders
        {
            sealed class One { internal int Uses; internal List<Candidate> Files; }

            readonly Dictionary<string, One> _folders = new Dictionary<string, One>(StringComparer.OrdinalIgnoreCase);
            internal readonly long Cutoff = DateTime.UtcNow.ToFileTimeUtc();

            internal SharedFolders(IEnumerable<WinappPlace> places)
            {
                foreach (var place in places)
                {
                    if (place.Folders) continue;     // (its folders go too, and are listed with their files)
                    string key = KeyOf(place);
                    if (!_folders.TryGetValue(key, out var one)) _folders[key] = one = new One();
                    one.Uses++;
                }
            }

            static string KeyOf(WinappPlace place) => place.Folder.TrimEnd('\\') + (place.Inside ? "\\*" : "");

            /// <summary>The files in a place, of any name; null when no other place shares it.</summary>
            internal List<Candidate> In(WinappPlace place, CancellationToken ct)
            {
                if (place.Folders || !_folders.TryGetValue(KeyOf(place), out var one)) return null;
                lock (one)
                {
                    if (one.Files == null && one.Uses < 2) return null;
                    var files = one.Files ??= RuleFiles.FilesIn(place, Cutoff, null, ct);
                    if (--one.Uses == 0) one.Files = null;
                    return files;
                }
            }
        }

        /// <summary>The files a rule would remove, as they were when they were listed.</summary>
        internal sealed class RuleFiles
        {
            readonly List<Candidate> _files = new List<Candidate>();
            readonly List<OldDir> _folders = new List<OldDir>();
            readonly long _cutoff;
            internal long Bytes { get; private set; }
            internal int Count => _files.Count;
            /// <summary>The largest first.</summary>
            internal (string Path, long Bytes) this[int i] => (_files[i].Path, _files[i].Size);

            /// <param name="places">Each is told what was found in it.</param>
            /// <param name="spared">Whether a file, by its folder with a \ at the end and its name, is left alone.</param>
            /// <param name="seen">Files that count already, for this rule or another of the same run.</param>
            /// <param name="shared">The folders that several rules of the run name.</param>
            internal RuleFiles(IEnumerable<WinappPlace> places, Func<string, string, bool> spared, HashSet<string> seen, CancellationToken ct, SharedFolders shared = null)
            {
                // (what is written from now on stays)
                _cutoff = shared?.Cutoff ?? DateTime.UtcNow.ToFileTimeUtc();
                foreach (var place in places)
                {
                    ct.ThrowIfCancellationRequested();
                    place.Bytes = place.Files = 0;
                    var folders = place.Folders ? new List<OldDir>() : null;
                    var found = shared?.In(place, ct) ?? FilesIn(place, _cutoff, folders, ct);
                    int real = place.Folder.TrimEnd('\\').Length;
                    foreach (var file in found)
                    {
                        int slash = file.Path.LastIndexOf('\\') + 1;
                        string name = file.Path.Substring(slash), folder = file.Path.Substring(0, slash);
                        if (place.Names != null && !AnyMatches(name, place.Names) || spared(folder, name) || place.Listed != null && spared(place.Listed + folder.Substring(real), name) ||
                            Safety.WhyKept(file.Path, false) != null || !seen.Add(file.Path)) continue;
                        _files.Add(file);
                        place.Files++;
                        place.Bytes += file.Size;
                    }
                    Bytes += place.Bytes;
                    if (folders == null) continue;
                    _folders.AddRange(folders);
                    if (Itself(place.Folder) is OldDir itself) _folders.Add(itself);
                }
                _files.Sort((a, b) => b.Size != a.Size ? b.Size.CompareTo(a.Size) : string.CompareOrdinal(a.Path, b.Path));
            }

#if TESTS
            /// <summary>For a picture: files that are nowhere.</summary>
            internal RuleFiles(IEnumerable<(string Path, long Bytes)> files)
            {
                foreach (var (path, bytes) in files)
                {
                    _files.Add(new Candidate { Path = path, Size = bytes });
                    Bytes += bytes;
                }
            }
#endif

            internal static List<Candidate> FilesIn(WinappPlace place, long cutoff, List<OldDir> folders, CancellationToken ct)
            {
                var found = new List<Candidate>();
                Collect(place.Folder.Length == 3 ? place.Folder : place.Folder.TrimEnd('\\'), place.Inside ? null : "*", cutoff, null, new Result(), ct, found, folders);
                return found;
            }

            static bool AnyMatches(string name, string[] patterns)
            {
                foreach (string pattern in patterns) if (Matches(name, pattern)) return true;
                return false;
            }

            static OldDir? Itself(string folder)
            {
                using var handle = Native.CreateFileW(Long(folder), Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_ALL, IntPtr.Zero,
                    Native.OPEN_EXISTING, Native.FILE_FLAG_OPEN_REPARSE_POINT | Native.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
                if (handle.IsInvalid || !RawFiles.GetFileInformationByHandle(handle, out var info) || (info.Attributes & ATTR_REPARSE) != 0) return null;
                return new OldDir { Path = folder, Created = info.CreationTime, FileId = ((long)info.IndexHigh << 32) | info.IndexLow, Depth = -1 };
            }

            /// <summary>Removes these files and no other: one that was changed or replaced since it was listed stays, as does one in use.</summary>
            internal Result Clean(CancellationToken ct, Progress progress)
            {
                var result = new Result();
                foreach (var drive in _files.GroupBy(file => char.ToUpperInvariant(file.Path[0])))
                {
                    var files = drive.ToList();
                    using var anchor = Anchor(files[0].Path, out int rootLength);
                    if (anchor.IsInvalid) { result.Failed += files.Count; continue; }
                    IntPtr root = anchor.DangerousGetHandle();
                    Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = ThreadsFor(files[0].Path), CancellationToken = ct }, file =>
                    {
                        WorkPause.Point(ct);
                        if (ct.IsCancellationRequested) return;
                        if (RemovePreviewedFile(root, rootLength, file, _cutoff))
                        {
                            Interlocked.Increment(ref result.Files);
                            Interlocked.Add(ref result.Bytes, file.Size);
                            Interlocked.Increment(ref progress.Files);
                            Interlocked.Add(ref progress.Bytes, file.Size);
                            progress.Current = file.Path;
                            progress.Removed?.Invoke(file.Path, file.Size);
                        }
                        else Interlocked.Increment(ref result.Failed);
                        Interlocked.Add(ref progress.Handled, file.Size);
                    });
                }
                // the deepest first; Windows removes none that still has something in it
                foreach (var drive in _folders.GroupBy(folder => char.ToUpperInvariant(folder.Path[0])))
                {
                    var folders = drive.OrderByDescending(folder => folder.Path.Length).ToList();
                    using var anchor = Anchor(folders[0].Path, out int rootLength);
                    if (anchor.IsInvalid) continue;
                    foreach (var folder in folders)
                    {
                        WorkPause.Point(ct);
                        ct.ThrowIfCancellationRequested();
                        if (Safety.WhyKept(folder.Path, true) == null && RemovePreviewedFile(anchor.DangerousGetHandle(), rootLength,
                            new Candidate { Path = folder.Path, FileId = folder.FileId, Created = folder.Created }, _cutoff, directory: true))
                            progress.Removed?.Invoke(folder.Path, -1);
                    }
                }
                return result;
            }
        }
    }
}
