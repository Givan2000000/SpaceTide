using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Spacetide.Core.Cleanup
{
    public static partial class CleanupRunner
    {
        /// <summary>A read-only snapshot of the files that passed the cleanup walk. A folder is a contiguous
        /// range of paths in ordinal order. Its byte total comes from two offsets, including when navigating back.</summary>
        internal sealed partial class FilePreview
        {
            internal readonly struct Entry
            {
                internal Entry(string path, long bytes, int first, int end, bool folder)
                {
                    Path = path;
                    Bytes = bytes;
                    First = first;
                    End = end;
                    IsFolder = folder;
                }

                public string Path { get; }
                public long Bytes { get; }
                internal int First { get; }
                internal int End { get; }
                public bool IsFolder { get; }
                public string Name => FileTree.NameIn(Path);
                public string Size => Format.Bytes(Bytes);
                public string Contents => IsFolder ? End - First == 1 ? "1 file" : $"{End - First:N0} files" : "File";
            }

            readonly List<Candidate> _files = new List<Candidate>();
            readonly int[] _order;
            readonly long[] _offsets;
            readonly long _cutoff;
            internal Entry Root { get; }

#if TESTS
            /// <summary>A folder of the made-up drive, for a picture.</summary>
            internal FilePreview(FileTree tree, string folder)
            {
                foreach (int file in tree.Descendants(tree.FindByPath(folder)))
                    if (!tree.IsDir(file)) _files.Add(new Candidate { Path = tree.GetPath(file), Size = tree.Size[file] });
                _order = ParallelSort.Positions(_files.Count);
                Array.Sort(_order, (a, b) => string.CompareOrdinal(_files[a].Path, _files[b].Path));
                _offsets = new long[_order.Length + 1];
                for (int i = 0; i < _order.Length; i++) _offsets[i + 1] = _offsets[i] + _files[_order[i]].Size;
                Root = new Entry(folder.TrimEnd('\\'), _offsets[_order.Length], 0, _order.Length, true);
            }
#endif

            internal FilePreview(CleanupItem item, CancellationToken ct)
            {
                string folder = Path.GetFullPath(item.Folders[0]).TrimEnd('\\');
                var result = new Result();
                _cutoff = (DateTime.UtcNow - item.MinAge).ToFileTimeUtc();
                Collect(folder, item.FilePattern, _cutoff,
                    item.ExcludeDirs, result, ct, _files, null);
                if (result.Failed > 0) throw new IOException(result.Errors[0]);
                int n = _files.Count;
                _order = new int[n];
                string[] paths = new string[n];
                for (int i = 0; i < n; i++) { _order[i] = i; paths[i] = _files[i].Path; }
                ParallelSort.Sort(_order, (a, b) => string.CompareOrdinal(paths[a], paths[b]));
                ct.ThrowIfCancellationRequested();
                _offsets = new long[_order.Length + 1];
                for (int i = 0; i < _order.Length; i++) _offsets[i + 1] = _offsets[i] + _files[_order[i]].Size;
                Root = new Entry(folder, _offsets[_order.Length], 0, _order.Length, true);
            }

            /// <summary>The folder with this path; null when nothing in it can be cleaned.</summary>
            internal Entry? Find(string path)
            {
                if (path == Root.Path) return Root.End > 0 ? Root : (Entry?)null;
                if (path == null || path.Length <= Root.Path.Length) return null;
                // The separator keeps similarly named neighbours outside the range.
                string prefix = path + "\\";
                int first = 0, hi = _order.Length;
                while (first < hi)
                {
                    int mid = first + (hi - first) / 2;
                    if (string.CompareOrdinal(_files[_order[mid]].Path, prefix) < 0) first = mid + 1;
                    else hi = mid;
                }
                if (first == _order.Length || !_files[_order[first]].Path.StartsWith(prefix, StringComparison.Ordinal)) return null;
                int end = After(prefix, first + 1, _order.Length);
                return new Entry(path, _offsets[end] - _offsets[first], first, end, true);
            }

            // All files with this prefix are adjacent in the ordinal index.
            int After(string prefix, int end, int hi)
            {
                while (end < hi)
                {
                    int mid = end + (hi - end) / 2;
                    if (_files[_order[mid]].Path.StartsWith(prefix, StringComparison.Ordinal)) end = mid + 1;
                    else hi = mid;
                }
                return end;
            }

            internal Entry[] Children(Entry folder)
            {
                var rows = new List<Entry>();
                for (int i = folder.First; i < folder.End;)
                {
                    string path = _files[_order[i]].Path;
                    int slash = path.IndexOf('\\', folder.Path.Length + 1);
                    int end = i + 1;
                    if (slash >= 0)
                    {
                        end = After(path.Substring(0, slash + 1), end, folder.End);
                        path = path.Substring(0, slash);
                    }
                    rows.Add(new Entry(path, _offsets[end] - _offsets[i], i, end, slash >= 0));
                    i = end;
                }
                var indices = new int[rows.Count];
                for (int i = 0; i < indices.Length; i++) indices[i] = i;
                ParallelSort.Sort(indices, (a, b) =>
                {
                    int bySize = rows[b].Bytes.CompareTo(rows[a].Bytes);
                    return bySize != 0 ? bySize : a.CompareTo(b);
                });
                var ordered = new Entry[indices.Length];
                for (int i = 0; i < indices.Length; i++) ordered[i] = rows[indices[i]];
                return ordered;
            }
        }
    }
}
