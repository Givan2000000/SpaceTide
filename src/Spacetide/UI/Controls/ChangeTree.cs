using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What changed between two scans as a tree of its own, for a map: only the files and folders that did and the folders
    /// around them, each as large as its change and not as the thing itself.  What is gone has its place in it too.
    /// </summary>
    internal sealed class ChangeTree
    {
        internal enum Kind : byte { New, Grew, Shrank, Deleted, Edited }

        internal FileTree Tree { get; private set; }
        /// <summary>Of every entry of the tree; a folder counts by what is in it.</summary>
        internal byte[] Kinds { get; private set; }
        /// <summary>What everything listed comes to, by kind.  A folder counts with what the rows inside it do not say.</summary>
        internal readonly long[] Sums = new long[5];
        internal readonly int[] Counts = new int[5];
        /// <summary>How many boxes are of a kind: a folder has one only for what the rows inside it do not say.</summary>
        internal readonly int[] Boxes = new int[5];
        /// <summary>By how much the files changed that Windows keeps memory in; null where there are none, or nothing else.</summary>
        internal long? Memory { get; private set; }
        internal bool MemoryShown { get; private set; }
        internal bool AllKinds { get; private set; }
        long[] _more, _less;
        int _rests;   // from this entry on they stand for the rest of the folder they are in

        /// <summary>What changed about it: the space on the disk, or where that is as it was, the size.</summary>
        internal static long Amount(Snapshots.Change c) => c.Delta != 0 ? c.Delta : c.NowSize - c.ThenSize;

        internal static Kind KindOf(Snapshots.Change c) => c.IsNew ? Kind.New : c.IsGone ? Kind.Deleted :
            Amount(c) is long amount && amount > 0 ? Kind.Grew : amount < 0 ? Kind.Shrank : Kind.Edited;

        /// <param name="scope">The location in <paramref name="scan"/> that was compared.</param>
        /// <param name="all">Changes of every kind are listed; else a folder is not counted the other way for what the others do in it.</param>
        /// <param name="memory">The files that Windows keeps memory in have boxes as well, though there are others.</param>
        internal static ChangeTree Of(IReadOnlyList<Snapshots.Change> rows, FileTree scan, int scope, bool all, bool memory, CancellationToken stop)
        {
            var result = new ChangeTree { MemoryShown = memory, AllKinds = all };
            var ofWindows = rows.Where(row => FileTypes.IsMemoryFile(row.Path)).ToList();
            if (ofWindows.Count > 0 && ofWindows.Count < rows.Count)
            {
                result.Memory = ofWindows.Sum(Amount);
                if (!memory) rows = rows.Except(ofWindows).ToList();
            }
            var b = new TreeBuilder(rows.Count + rows.Count / 4 + 16, rows.Count * 24 + 4096, false);
            try
            {
                bool set = scan.IsSet && scope == scan.Root;
                var parents = new List<int>(rows.Count + 16);
                var kinds = new List<byte>(rows.Count + 16);
                var leaf = new List<long>(rows.Count + 16);      // the change of a box with nothing in it
                var folders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int Add(int parent, string name, bool folder)
                {
                    parents.Add(parent);
                    kinds.Add((byte)Kind.Edited);
                    leaf.Add(0);
                    return b.AddNode(parent, name, folder ? NodeFlags.Directory : NodeFlags.None);
                }
                int root = Add(-1, scan.GetName(scope), true);
                var tops = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (set) foreach (int child in scan.Children(scan.Root)) tops[scan.GetName(child).TrimEnd('\\')] = scan.GetName(child);
                else folders[Snapshots.KeyOf(scan, scope)] = root;
                int FolderAt(string path)
                {
                    if (folders.TryGetValue(path, out int at)) return at;
                    if (set && tops.TryGetValue(path, out string top)) return folders[path] = Add(root, top, true);
                    int cut = path.LastIndexOf('\\');
                    int above = cut <= 0 ? -1 : FolderAt(path.Substring(0, cut));
                    return above < 0 ? -1 : folders[path] = Add(above, path.Substring(cut + 1), true);
                }
                var rowOf = new List<int>(rows.Count + 16);
                for (int i = 0; i < rows.Count; i++)
                {
                    if ((i & 4095) == 0) stop.ThrowIfCancellationRequested();
                    string path = rows[i].Path;
                    int cut = path.LastIndexOf('\\'), node = rows[i].Folder ? FolderAt(path) : cut <= 0 ? -1 : FolderAt(path.Substring(0, cut));
                    if (node < 0) continue;
                    if (!rows[i].Folder) node = Add(node, path.Substring(cut + 1), false);
                    while (rowOf.Count <= node) rowOf.Add(-1);
                    rowOf[node] = i;
                }
                int count = parents.Count;
                while (rowOf.Count < count) rowOf.Add(-1);

                // From the inside out (a folder stands before what is in it): what is listed in a folder is no change of its own.
                var disk = new long[count];
                var size = new long[count];
                var holds = new bool[count];
                var own = new long[count];
                for (int node = count - 1; node >= 0; node--)
                {
                    if (rowOf[node] >= 0)
                    {
                        var row = rows[rowOf[node]];
                        long delta = row.Delta, bytes = row.NowSize - row.ThenSize;
                        own[node] = delta != 0 || disk[node] != 0 ? delta - disk[node] : bytes - size[node];
                        (disk[node], size[node]) = (delta, bytes);
                    }
                    if (node == root) break;
                    int parent = parents[node];
                    holds[parent] = true;
                    disk[parent] += disk[node];
                    size[parent] += size[node];
                }
                result._rests = count;
                void Leaf(int node, Kind kind, long amount)
                {
                    (kinds[node], leaf[node]) = ((byte)kind, amount);
                    b.Size[node] = b.Alloc[node] = Math.Max(1, Math.Abs(amount));
                    result.Sums[(int)kind] += Math.Abs(amount);
                    result.Boxes[(int)kind]++;
                }
                for (int node = 0; node < count; node++)
                {
                    if (rowOf[node] < 0) continue;
                    var row = rows[rowOf[node]];
                    var kind = KindOf(row);
                    result.Counts[(int)kind]++;
                    if (!holds[node])
                    {
                        Leaf(node, kind, own[node]);
                        continue;
                    }
                    if (own[node] == 0 || !all && own[node] > 0 != Amount(row) > 0) continue;
                    Leaf(Add(node, Words.Get("Everything else"), false),
                        own[node] > 0 ? kind == Kind.New ? kind : Kind.Grew : kind == Kind.Deleted ? kind : Kind.Shrank, own[node]);
                }
                stop.ThrowIfCancellationRequested();
                result.Kinds = kinds.ToArray();
                (result._more, result._less) = (new long[leaf.Count], new long[leaf.Count]);
                for (int node = leaf.Count - 1; node >= 0; node--)
                {
                    if (leaf[node] > 0) result._more[node] += leaf[node];
                    else result._less[node] -= leaf[node];
                    if (node == root) continue;
                    result._more[parents[node]] += result._more[node];
                    result._less[parents[node]] += result._less[node];
                }
                var built = b;
                b = null;
                result.Tree = FileTree.Build(built, root, set ? scan.RootPath : scan.GetPath(scope), preferFileBacked: false);
                if (set) result.Tree.Parts = tops.Values.ToArray();
                return result;
            }
            finally { b?.Dispose(); }
        }

        /// <summary>The path of a box; what stands for the rest of a folder has that of the folder.</summary>
        internal string PathOf(int node) => Tree.GetPath(node >= _rests ? Tree.Parent[node] : node);

        /// <summary>The box of a path, or of the nearest folder around it that has one.</summary>
        internal int NodeOf(string path)
        {
            for (; path != null; path = FileTree.Above(path))
                if (Tree.FindByPath(path) is int node && node >= 0) return node;
            return -1;
        }

        /// <summary>By how much what is listed in a folder grew, and by how much it shrank.</summary>
        internal (long More, long Less) In(int node) => (_more[node], _less[node]);

        /// <summary>"+28 KB", and of a folder in which both happened "+1.2 GB  -300 MB".</summary>
        internal string Says(int node)
        {
            var (more, less) = In(node);
            if (more > 0 || less > 0) return (more > 0 ? Format.SignedBytes(more) : "") + (more > 0 && less > 0 ? "  " : "") + (less > 0 ? Format.SignedBytes(-less) : "");
            return Words.Alone(Words.Get(Tree.IsDir(node) && Tree.ChildCount[node] > 0 ? "Changed" : (Kind)Kinds[node] == Kind.New ? "new" : (Kind)Kinds[node] == Kind.Deleted ? "gone" : "Changed"));
        }

        internal static string SaysOfSmall(int kind, long bytes) =>
            kind < 0 ? Format.Bytes(bytes) : kind == (int)Kind.Edited ? Words.Get("Changed") : Format.SignedBytes(kind == (int)Kind.Shrank || kind == (int)Kind.Deleted ? -bytes : bytes);
    }
}
