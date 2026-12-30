using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    internal partial class CopyView
    {
        // An explicit Move is its own batch. Never silently move things that were waiting to be copied.
        internal bool OpenMove(FileTree tree, IList<int> nodes)
        {
            if (Busy()) return false;
            int version = tree.Version;
            if (!NewMove()) return false;
            if (tree != AppState.I.Tree || tree.Version != version)
            {
                _main.Toast(Words.Get("The scan changed. Select the files again."));
                return false;
            }
            Picked.Scanned = new ScanFiles(tree, nodes);
            Picked.Refresh();
            return true;
        }

        bool Busy()
        {
            if (_adding) _main.Toast(Words.Get("Wait until the items are added, or stop."));
            else if (_stop != null) _main.Toast(Words.Get("Wait for Copy / Move to finish before adding more."));
            return _adding || _stop != null;
        }

        // An empty list, and every choice of a move as it starts out; false when what is listed is to stay.
        bool NewMove()
        {
            if (Picked.Total > 0 && !Dialogs.Confirm(_main, Words.Get("Start a new move?"),
                string.Format(Words.Get("Replace the Copy / Move list ({0}) with these files? This only changes the list."), ToolList.Count(Picked.Total, "item", "items")),
                Words.Get("Replace list"), review: true)) return false;
            _main.EndUndo(ToolList.Cleared);
            Picked.Scanned = null;
            _queue.Clear();
            Picked.ResetFilters();
            To.Clear();
            MoveMode.IsChecked = true;
            SortInto.Choices[0].IsChecked = true;
            InPlace.IsChecked = KeepFolders.IsChecked = false;
            MoveClash.Choices[1].IsChecked = true;
            return true;
        }

        /// <summary>Lists the files of a folder (or several, as a set of locations), to be sorted into subfolders where they are.
        /// The folders inside it can be added, whose files are then sorted in the same way.</summary>
        internal async void SortFolder(string folder)
        {
            if (Busy()) return;
            _adding = true;
            UpdateBar();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            List<Item> files = null;
            var inside = new List<string>();
            string problem = null;
            try
            {
                using var loading = Loading.Begin(this, Words.Get("Listing source files"), delayBar: true);
                await Task.Run(() =>
                {
                    string[] parts = ScanSet.Parts(folder);
                    files = Organizer.FilesIn(parts, false, new NameSearch.Query(""), int.MaxValue, out _, CancellationToken.None,
                        (path, e) => new Item(path, false, e.Size, modified: e.Modified), inside);
                });
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { problem = ex.Message; }
            finally { _adding = false; }
            if (_main.IsClosed) return;
            UpdateBar();
            if (problem != null)
            {
                Dialogs.Info(_main, Words.Get("Move and sort files"), string.Format(Words.Get("Could not list it: {0}"), CopyStatus.Reason(problem)));
                return;
            }
            if (!NewMove()) return;
            InPlace.IsChecked = true;
            _adding = true;
            UpdateBar();
            var rules = IgnoredPaths.Current;
            try { await Picked.Grow(files, () => { foreach (var file in files) Add(file); }, watch, findFirst: false); }
            finally { FinishAdding(rules); }
            if (_main.IsClosed) return;
            if (inside.Count > 0)
                Picked.Missing.Show(string.Format(Words.Get(inside.Count == 1 ? "{0} subfolder is not listed" : "{0} subfolders are not listed"), inside.Count.ToString("N0")),
                    new List<(string, bool, string)>(), 0, Words.Get("Add to the list"), () => _ = AddPaths(inside.ToArray()));
            else if (files.Count == 0) _main.Toast(Words.Get("No files found."));
        }

        // The ranking belongs to the results page. Keep its integers, resolve paths only as rows come into view or the move
        // reads its next group.  What was added by path afterwards comes after them.
        sealed class ScanFiles : QueueList.Results
        {
            internal readonly FileTree Tree;
            readonly int _version;
            IPickedItem[] _more = Array.Empty<IPickedItem>();
            List<int> _nodes;
            BitArray _included;

            internal ScanFiles(FileTree tree, IList<int> nodes)
            {
                Tree = tree;
                _version = tree.Version;
                _nodes = nodes as List<int> ?? nodes.ToList();
            }

            internal override int Count => _nodes.Count + _more.Length;
            internal override bool Empty => _nodes.Count == 0;
            internal override int FromScan => _nodes.Count;
            internal override PickedItems Now(IPickedItem[] added)
            {
                _more = added;
                return (PickedItems)MemberwiseClone();   // (its lists are replaced, never changed)
            }

            /// <summary>The file of the scan behind a number; -1 for what was added by path.</summary>
            internal int Node(int i) => i < _nodes.Count ? _nodes[i] : -1;
            Item More(int i) => (Item)_more[i - _nodes.Count];

            internal override IPickedItem this[int i]
            {
                get
                {
                    int node = Node(i);
                    return node < 0 ? More(i) : new Item(Tree.GetPath(node), false, Tree.Size[node], modified: Tree.Modified[node]) { Node = node };
                }
            }
            internal override string Path(int i) => Node(i) < 0 ? More(i).Path : Tree.GetPath(Node(i));
            internal override string Name(int i) => Node(i) < 0 ? More(i).Name : Tree.GetName(Node(i));
            internal override bool NameMatches(int i, NameSearch.Query filter)
            {
                int node = Node(i);
                return node < 0 ? base.NameMatches(i, filter) : NameSearch.Matches(Tree, node, filter, null);
            }
            internal override string Folder(int i) => FileTree.FolderOf(Path(i));
            internal override bool IsFolder(int i) => Node(i) < 0 && More(i).IsFolder;
            internal override long Bytes(int i) => Node(i) < 0 ? More(i).Bytes : Tree.Size[Node(i)];
            internal override long Files(int i) => Node(i) < 0 ? More(i).FileCount : 1;
            internal override bool Gone(int i) => Node(i) < 0 && More(i).Gone;
            internal override long Modified(int i) => Node(i) < 0 ? More(i).Modified : Tree.Modified[Node(i)];

            internal override bool SizesUnchanged => Current && Tree.LiveSession == null;
            internal bool Current => _version == Tree.Version;
            internal void Check()
            {
                if (_version != Tree.Version) throw new IOException(Words.Get("The scan changed. Open the matching files again."));
            }

            internal bool ContainsPath(string path)
            {
                int node = Tree.FindByPath(path);
                if (node < 0) return false;
                if (_included == null)
                {
                    _included = new BitArray(Tree.Count);
                    foreach (int n in _nodes) _included[n] = true;
                }
                return node < _included.Length && _included[node];
            }

            internal void ExcludeIgnored()
            {
                var rules = IgnoredPaths.Current;
                if (!rules.Active) return;
                var filtered = rules.Apply(Tree);
                if (filtered == Tree) return;
                _nodes = _nodes.Where(n => filtered.Has(n, NodeFlags.Exists)).ToList();
                _included = null;
            }

            internal override void Restore(IEnumerable<string> added)
            {
                ExcludeIgnored();
                BitArray replaced = null;
                foreach (string path in added)
                {
                    int node = Tree.FindByPath(path);
                    if (node >= 0) (replaced ??= new BitArray(Tree.Count))[node] = true;
                }
                if (replaced != null) Remove(replaced);
            }

            internal override void Remove(IEnumerable<IPickedItem> items, Func<string, bool> removeAdded)
            {
                var removed = new BitArray(Tree.Count);
                foreach (Item item in items)
                    if (item.Node < 0) removeAdded(item.Path);
                    else removed[item.Node] = true;
                Remove(removed);
            }

            internal void Remove(BitArray removed)
            {
                _nodes = _nodes.Where(n => !removed[n]).ToList();
                _included = null;
            }
        }
    }
}
