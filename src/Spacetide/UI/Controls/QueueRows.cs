using System;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What a list of picked files and folders holds, by number.  Everything is asked for by number, so that a long list of
    /// scan results (<see cref="CopyView"/>) can answer from the scan and make an item only when its row is looked at.
    /// </summary>
    internal class PickedItems
    {
        readonly IPickedItem[] _items;

        internal PickedItems(IPickedItem[] items) => _items = items;

        internal FileErasure.Target[] DeleteTargets => _items as FileErasure.Target[];
        internal virtual int Count => _items.Length;
        internal virtual bool SizesUnchanged => true;
        internal virtual IPickedItem this[int i] => _items[i];
        internal virtual string Path(int i) => _items[i].Path;
        internal virtual string Name(int i) => _items[i].Name;
        internal virtual string Folder(int i) => _items[i] is FileErasure.Target target ? target.Key.Folder : FileTree.FolderOf(_items[i].Path);
        internal virtual bool IsFolder(int i) => _items[i].IsFolder;
        internal virtual long Bytes(int i) => _items[i].Bytes;
        internal virtual long Files(int i) => _items[i].FileCount;
        internal virtual long Modified(int i) => _items[i].Modified;
        internal virtual bool Gone(int i) => _items[i] is IListedItem { Gone: true };

        /// <summary>Plain words and wildcards only. Delete holds the path, Copy / Move keeps the name too.</summary>
        internal virtual bool NameMatches(int i, NameSearch.Query filter)
        {
            var item = this[i];
            return item is FileErasure.Target target ? NameSearch.FileNameHolds(target.Key.Text, filter)
                : NameSearch.Matches(new NameSearch.Row { Name = item.Name }, filter);
        }
    }

    /// <summary>How much some of the listed items are, together.</summary>
    internal sealed class PickedSum
    {
        internal int Count, Folders;
        internal long Bytes, Files;
        /// <summary>A folder no scan holds has no size until the page reads it: the sums are at least this much.</summary>
        internal bool More;

        internal void Add(PickedItems items, int i)
        {
            Count++;
            if (items.IsFolder(i)) Folders++;
            long bytes = items.Bytes(i), files = items.Files(i);
            Bytes += Math.Max(0, bytes);
            Files += Math.Max(0, files);
            More |= bytes < 0 || files < 0;
        }

        internal PickedSum Without(PickedSum other) => new PickedSum
        {
            Count = Count - other.Count, Folders = Folders - other.Folders,
            Bytes = Bytes - other.Bytes, Files = Files - other.Files
        };

        internal string Size => More ? Bytes == 0 ? "" : string.Format(Words.Get("{0} and more"), Format.Bytes(Bytes)) : Format.Bytes(Bytes);
    }

    /// <summary>One row of the list, made when it comes into view.</summary>
    internal sealed class QueueRow : FixedRow
    {
        /// <summary>Its place in the list as it is sorted, and the number of its item.</summary>
        internal readonly int Place, Number;
        internal IPickedItem Item { get; }

        public string Path => Item.Path;
        public string Name => Item.Name;
        public override string ToString() => Name;
        public string Folder => FileTree.FolderOf(Item.Path);
        public string Size => Item.Bytes < 0 ? "" : Format.Bytes(Item.Bytes);
        public string Files => Item.IsFolder && Item.FileCount >= 0 ? Item.FileCount.ToString("N0") : "";
        public string Contents => Item.Contents;
        public string Changed => Item.Modified > 0 ? Settings.Current.LastChange(Item.Modified) : "";
        public string Tag => Gone ? Words.Get("Gone") : Safety.IsSystem(Item.Path) ? Words.Get("System") : null;
        bool Gone => Item is IListedItem { Gone: true };
        public string TagInk => Gone ? "Warning" : "Muted";
        public ItemSymbol Icon { get; }
        public double BarShare { get; }
        public double BarWithin => 0;
        public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, _kind, Item.Modified) : null;
        readonly FileCategory _kind;

        /// <summary>How far the bar of an item goes: that of the largest one listed all the way (<see cref="GridColumns.BarsTo"/>).</summary>
        internal static double Share(long bytes, long most) => most > 0 && bytes > 0 ? bytes / (double)most : 0;

        /// <param name="most">The size of the largest item listed.</param>
        internal QueueRow(int place, int number, IPickedItem item, long most)
        {
            Place = place;
            Number = number;
            Item = item;
            BarShare = Share(item.Bytes, most);
            _kind = KindOf(item, out var icon);
            Icon = icon;
        }

        /// <summary>The kind of a file, or the one that fills a folder of the open scan.</summary>
        internal static FileCategory KindOf(IPickedItem item, out ItemSymbol icon)
        {
            var tree = AppState.I.Tree;
            var kind = KindOf(item, tree, out int node);
            icon = node >= 0 ? ItemSymbol.For(tree, node, item.Name, kind) : ItemSymbol.ForPath(item.Path, item.IsFolder);
            return kind;
        }

        /// <param name="node">The folder in this scan; -1 for a file, or a folder it does not hold.</param>
        internal static FileCategory KindOf(IPickedItem item, FileTree tree, out int node)
        {
            node = tree != null && item.IsFolder ? tree.FindByPath(item.Path) : -1;
            return node >= 0 ? FolderKinds.ForItem(tree, node) : item.IsFolder ? FileCategory.Folder : FileTypes.OfName(item.Name);
        }
    }
}
