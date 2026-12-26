using System;
using System.Collections.Generic;

namespace Spacetide.Core.Duplicates
{
    /// <summary>
    /// Files with several names (hard links).  A scan counts the size of such a file at one name and has 0 at the others: here
    /// each of those leads to the name with the size.
    /// </summary>
    internal sealed class LinkedNames
    {
        const int None = -1, Several = -2;
        static readonly int[] NoNames = new int[0];

        readonly FileTree _tree;
        readonly Dictionary<int, int> _first = new Dictionary<int, int>();
        readonly Dictionary<int, List<int>> _names = new Dictionary<int, List<int>>();

        /// <param name="names">Files of the scan whose size is counted at another name.</param>
        internal LinkedNames(FileTree tree, List<int> names)
        {
            _tree = tree;
            if (names.Count == 0) return;
            var found = new Dictionary<(long, long, int), int>(names.Count);
            foreach (int name in names) found[Key(name)] = None;
            for (int node = 0; node < tree.Count; node++)
                if (tree.Has(node, NodeFlags.HardLink) && SimilarFolders.IsThere(tree, node) && Key(node) is var key && found.TryGetValue(key, out int first))
                    found[key] = first == None ? node : Several;
            foreach (int name in names)
            {
                int first = found[Key(name)];
                if (first < 0) continue;
                _first[name] = first;
                if (!_names.TryGetValue(first, out var others)) _names[first] = others = new List<int>(1);
                others.Add(name);
            }
        }

        // The number of the file on its drive.  A scan of a whole drive has it for one name only: there the same name with the very
        // same time of its last change has to do, and where several fit, none is taken.
        (long, long, int) Key(int node) => _tree.FileId != null ? (_tree.FileId[node], 0, Location(node)) : (_tree.Modified[node], SimilarFolders.NameKey(_tree, node), Location(node));

        int Location(int node)
        {
            if (!_tree.IsSet) return 0;
            while (_tree.Parent[node] != _tree.Root && node != _tree.Root) node = _tree.Parent[node];
            return node;
        }

        /// <summary>The name the size is counted at: the file itself, unless it is a further name of one.</summary>
        internal int First(int file) => _first.Count > 0 && _first.TryGetValue(file, out int first) ? first : file;
        internal IReadOnlyList<int> Others(int first) => _names.TryGetValue(first, out var names) ? names : (IReadOnlyList<int>)NoNames;
        internal long SizeOf(int file) => _tree.Size[First(file)];
        internal long OnDisk(int file) => _tree.Alloc[First(file)];
        /// <summary>The scan did not say how large it is.</summary>
        internal bool Unknown(int file) => _tree.Has(First(file), NodeFlags.LinkDuplicate);
    }
}
