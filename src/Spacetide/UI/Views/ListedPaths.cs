using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Rename;

namespace Spacetide.UI.Views
{
    /// <summary>What a tool's list already has, for the window that adds more to it: asked by path, by folder, or for a whole scan.</summary>
    internal abstract class ListedPaths
    {
        internal abstract int Count { get; }
        /// <summary>The read-only list in the picker asks for just the paths on screen.</summary>
        internal abstract string PathAt(int index);
        /// <summary>Whether the list has this very item.</summary>
        internal abstract bool Has(string path);
        /// <summary>Whether the list may have something right in this folder: only what is there is looked up item by item.</summary>
        internal abstract bool HasIn(string folder);
        /// <summary>Which entries of a scan the list has.</summary>
        internal abstract bool[] In(FileTree tree, CancellationToken token);

        internal static readonly ListedPaths None = new Set(null);
        internal static ListedPaths Of(IEnumerable<string> paths) => new Set(paths);

        /// <summary>A list this long is asked itself: a path put together for each of its names takes more memory than the list.</summary>
        const int Long = 10_000;

        internal static ListedPaths Of(RenameList list)
        {
            if (list.Count >= Long) return new Names(list);
            var paths = new string[list.Count];
            for (int i = 0; i < paths.Length; i++) paths[i] = list.PathOf(i);
            return new Set(paths);
        }

        sealed class Set : ListedPaths
        {
            readonly HashSet<string> _paths;
            string[] _order;
            readonly Lazy<HashSet<string>> _folders;

            internal Set(IEnumerable<string> paths)
            {
                _paths = new HashSet<string>(paths ?? Array.Empty<string>(), StringComparer.Ordinal);
                _folders = new Lazy<HashSet<string>>(() =>
                {
                    var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string path in _paths) folders.Add(FileTree.FolderOf(path).TrimEnd('\\'));
                    return folders;
                });
            }

            internal override int Count => _paths.Count;
            internal override string PathAt(int index) => (_order ??= _paths.ToArray())[index];
            internal override bool Has(string path) => _paths.Contains(path);
            internal override bool HasIn(string folder) => _paths.Count > 0 && _folders.Value.Contains(folder.TrimEnd('\\'));

            internal override bool[] In(FileTree tree, CancellationToken token)
            {
                var nodes = new bool[tree.Count];
                foreach (string path in _paths)
                {
                    token.ThrowIfCancellationRequested();
                    int node = tree.FindByPath(path);
                    if (node >= 0) nodes[node] = true;
                }
                return nodes;
            }
        }

        // The names and folders stay where they are, in the list: only a table of their places is made, on all cores and
        // beside the window, which opens meanwhile.
        internal sealed class Names : ListedPaths
        {
            readonly RenameList _list;
            readonly Task<(int[] Places, int[] Folders)> _table;
            readonly Lazy<HashSet<string>> _folders;

            internal Names(RenameList list)
            {
                _list = list;
                _table = Task.Run(Make);
                _folders = new Lazy<HashSet<string>>(() =>
                {
                    var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var folder in list.Folders) folders.Add(folder.Path.TrimEnd('\\'));
                    return folders;
                });
            }

            internal override int Count => _list.Count;
            internal override string PathAt(int index) => _list.PathOf(index);
            internal override bool HasIn(string folder) => _folders.Value.Contains(folder.TrimEnd('\\'));

            internal override bool Has(string path)
            {
                string folder = FileTree.FolderOf(path).TrimEnd('\\');
                return Has(folder, NameComparer.Hash(folder), FileTree.NameIn(path));
            }

            static int PlaceOf(int folder, int name, int length) => (int)((uint)(folder * 31 + name) % (uint)length);

            (int[], int[]) Make()
            {
                var folders = new int[_list.Folders.Length];
                for (int f = 0; f < folders.Length; f++) folders[f] = NameComparer.Hash(_list.Folders[f].Path.TrimEnd('\\'));
                var places = new int[_list.Count + _list.Count / 2 + 1];
                Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, _list.Count, 16384), range =>
                {
                    for (int i = range.Item1; i < range.Item2; i++)
                    {
                        int at = PlaceOf(folders[_list.Folder[i]], NameComparer.Hash(_list.Name[i]), places.Length);
                        while (Interlocked.CompareExchange(ref places[at], i + 1, 0) != 0)
                            if (++at == places.Length) at = 0;
                    }
                });
                return (places, folders);
            }

            bool Has(string folder, int hash, string name)
            {
                var places = _table.Result.Places;
                for (int at = PlaceOf(hash, NameComparer.Hash(name), places.Length); places[at] != 0; at = at + 1 == places.Length ? 0 : at + 1)
                {
                    int i = places[at] - 1;
                    if (_list.Name[i] == name && _list.Folders[_list.Folder[i]].Path.TrimEnd('\\') == folder) return true;
                }
                return false;
            }

            // Folder by folder: a folder is found in the scan once, not once for each name in it.
            internal override bool[] In(FileTree tree, CancellationToken token)
            {
                var nodes = new bool[tree.Count];
                var folders = _table.Result.Folders;
                Parallel.For(0, folders.Length, new ParallelOptions { CancellationToken = token }, f =>
                {
                    int dir = tree.FindByPath(_list.Folders[f].Path);
                    if (dir < 0) return;
                    string folder = _list.Folders[f].Path.TrimEnd('\\');
                    foreach (int node in tree.Children(dir))
                        if (Has(folder, folders[f], tree.GetName(node))) nodes[node] = true;
                });
                return nodes;
            }
        }
    }
}
