using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The rows of the list and their check boxes. A check box marks the row for the items to add; the selection
    // is only where the keyboard is, so opening folders keeps every mark. Rows are made as they come into view.
    internal sealed partial class FindFilesDialog
    {
        internal readonly struct Pick
        {
            internal readonly FileTree Tree;
            internal readonly int Node, Version;
            internal readonly string Path;

            internal Pick(FileTree tree, int node, int version)
            {
                Tree = tree;
                Node = node;
                Version = version;
                Path = tree.GetPath(node);
            }

            internal bool Current => Tree.Version == Version && Tree.IsAlive(Node);
        }

        sealed class ListedRow
        {
            internal readonly int Place;
            public string Path { get; }

            internal ListedRow(int place, string path) => (Place, Path) = (place, path);
        }

        sealed class Row : INotifyPropertyChanged
        {
            readonly FindFilesDialog _owner;
            readonly PlaceFinder.Found _disk;
            readonly bool _withLocation;
            bool _marked, _partly;
            internal readonly int Place;
            internal readonly Pick Item;   // its Tree is null for a row read from the disk
            internal readonly string Restriction;

            internal bool Scanned => Item.Tree != null;
            public string Path => Scanned ? Item.Path : _disk.Path;
            public string Name => IsDrive && LocationButton.DriveName(Path) is string known && known != Path ? known : Scanned ? Item.Tree.GetName(Item.Node) : _disk.Name;
            public NameLine Line
            {
                get
                {
                    var line = NameLine.Of(Name, _owner._marks);
                    if (Safety.IsSystem(Path)) (line.Note, line.NoteInk) = (Words.Get("System"), "Text2");
                    return line;
                }
            }
            public override string ToString() => Name;
            public bool IsFolder => Scanned ? Item.Tree.IsDir(Item.Node) : _disk.Folder;
            internal bool IsDrive => Scanned ? ScanSet.IsDriveRoot(Item.Path) : _disk.Drive;
            long Bytes => Scanned ? Item.Tree.MetricOf(Item.Node) : _disk.Drive ? 0 : _disk.Size;
            public string Size => Scanned || !_disk.Drive ? Bytes < 0 ? "" : Format.Bytes(Bytes) : string.Format(Words.Get("{0} free"), Format.Bytes(_disk.Size));
            long Modified => Scanned ? Item.Tree.Modified[Item.Node] : _disk.Modified;
            public string Changed
            {
                get
                {
                    long time = Modified;
                    return time > 0 ? Settings.Current.LastChange(time) : "";
                }
            }
            public ItemSymbol Icon => Scanned ? ItemSymbol.For(Item.Tree, Item.Node, Item.Path) : ItemSymbol.ForPath(_disk.Path, _disk.Folder);
            public string MarkName => string.Format(Words.Get("Add {0}"), Name);
            public double BarShare => QueueRow.Share(Bytes, _owner._largest);
            public Brush BarInk => !ShareBars.BehindRows ? null : ShareBars.Row(0, !IsFolder ? Scanned ? FileTypes.Of(Item.Tree, Item.Node) : FileTypes.OfName(_disk.Name) :
                Scanned ? FolderKinds.Of(Item.Tree, Item.Node) : FileCategory.Folder, Modified);

            /// <summary>Delete: the item cannot be taken. The line under it says why; for a drive, and in a long list, the status alone does.</summary>
            public bool Barred { get; }
            public string Why => Barred && !IsDrive && !_owner._oneHeight ? CopyStatus.Reason(Restriction).Split('\n')[0] : null;
            public string Ink => "Text2";

            // (a drive is added with what is in it: nothing about that needs a reason)
            public string ProtectionReason => Restriction == null || _owner._rename && IsDrive ? null :
                (!_owner._rename ? Words.Get("SpaceTide can't delete this item.") : Words.Get("SpaceTide can't rename this folder.")) + "\n" + CopyStatus.Reason(Restriction);
            public bool CanMark { get; private set; }
            public string Note { get; private set; }
            public string NoteTip => ProtectionReason ?? Note;
            public event PropertyChangedEventHandler PropertyChanged;

            /// <summary>What a scanned folder holds.</summary>
            public string Files => Scanned && IsFolder ? Item.Tree.Files[Item.Node].ToString("N0") : "";
            public string Holds => Scanned && IsFolder ? Holding(Item.Tree, Item.Node) : null;

            public string Location => FileTree.FolderOf(Path);

            /// <summary>The folder a match is in. Below the open folder the part of the path they all share is left out.</summary>
            public string Where
            {
                get
                {
                    if (!_withLocation) return "";
                    string parent = Location, at = _owner._at;
                    if (at == null || parent == null) return parent;
                    if (PlaceFinder.SamePath(parent, at)) return Words.Get("This folder");
                    string prefix = at.TrimEnd('\\') + "\\";
                    return parent.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? parent.Substring(prefix.Length) : parent;
                }
            }

            public bool Marked => _marked;
            // Already on the page, directly or through a parent. A pending folder marks its children instead.
            public bool InList => !CanMark && !Barred && !Marked;

            /// <summary>The row's check box: a dash when only something inside the folder is ticked.</summary>
            public bool? Box
            {
                get => _marked ? true : _partly ? (bool?)null : false;
                set => _owner.MarkFrom(this, !_marked);
            }

            internal Row(FindFilesDialog owner, int place, Pick item, PlaceFinder.Found disk, string restriction)
            {
                _owner = owner;
                _withLocation = owner._searching;
                Place = place;
                Item = item;
                _disk = disk;
                Restriction = restriction;
                Barred = !owner._rename && restriction != null;
            }

            internal void Update(bool marked, bool canMark, string note)
            {
                bool partly = !marked && IsFolder && _owner.HoldsTicked(Path);
                if (marked == _marked && partly == _partly && canMark == CanMark && note == Note) return;
                _marked = marked;
                _partly = partly;
                CanMark = canMark;
                Note = note;
                Changes();
            }

            internal void Changes() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
        }

        /// <summary>"214 files, 6 folders".</summary>
        static string Holding(FileTree tree, int folder) =>
            Counted(tree.Files[folder], "file", "files") + (tree.Dirs[folder] == 0 ? "" : ", " + Counted(tree.Dirs[folder], "folder", "folders"));

        static string Counted(long count, string one, string many) => ToolList.Count(count, one, many);

        /// <summary>A list of a scan with more entries than this is ticked as a whole: as one item to add, not as one for each.</summary>
        const int TickedOneByOne = 500;
        bool LongList => _hits != null && _hits.Count > TickedOneByOne;

        readonly HeaderSort _sort;
        LazyRows<Row> _rows;
        bool _oneHeight;   // no row of a long list has a second line: where heights differ WPF asks for every row, seen or not, at each layout

        Row NewRow(Pick item, int place)
        {
            string restriction = null;
            if (_copy) restriction = null;   // a copy takes nothing away
            else if (!_rename) Safety.CanDelete(item.Tree, item.Node, item.Path, out restriction);
            else if (item.Tree.IsDir(item.Node)) restriction = RenameView.FolderRestriction(item.Tree, item.Node, item.Path, _renameFolderRestriction);
            return Shown(new Row(this, place, item, null, restriction));
        }

        // Without a scan only the path can be judged here. Rename and Delete check each item again when it is added.
        Row NewRow(PlaceFinder.Found item, int place) => item.Tree != null ? NewRow(new Pick(item.Tree, item.Node, item.Tree.Version), place) : Shown(new Row(this, place, default, item, DiskRestriction(item.Path, item.Folder)));

        Row Shown(Row row)
        {
            var (marked, canMark, note, _) = StateOf(row);
            row.Update(marked, canMark, note);
            return row;
        }

        // The folders take the color of what fills them, once that is known.
        void KindsReady(FileTree tree) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (tree == _tree) _rows?.Each(row => row.Changes());
        }));

        string DiskRestriction(string path, bool folder) => !folder || _copy ? null : _rename ? _renameFolderRestriction(path) :
            ScanSet.IsDriveRoot(path) ? Words.Get("A whole drive can't be deleted. Open it to choose the items inside.") : IgnoredPaths.Current.Block(path, true);

        /// <param name="grown">What was listed is the start of it, and stays as it is on the screen.</param>
        void SetRows(LazyRows<Row> rows, bool grown = false)
        {
            if (grown && _rows != null)
            {
                int current = Files.SelectedIndex;
                _rows = rows;
                Files.KeepPicks(() => Whole.Relist(rows, current < 0 ? null : rows[current]));
            }
            else
            {
                // (what is found on the disk is still growing when it is shown)
                _oneHeight = rows != null && (rows.Count > TickedOneByOne || _tree == null && _searching);
                Files.ItemsSource = _rows = rows;
                GridColumns.ScrollOf(Files)?.ScrollToTop();
            }
            UpdateRows();
        }

        // What among the items to add brings this row in with it, or null: a folder above it, or search results
        // taken whole. member: the row is itself one of those results.
        Entry Covering(Row row, out bool member)
        {
            member = false;
            int depth = 0;
            if (row.Scanned && ReferenceEquals(row.Item.Tree, _tree))
            {
                if (_byNode.Count == 0 && _batches.Count == 0) return null;
                var tree = _tree;
                foreach (var batch in _batches)
                    if (batch.Holds(row.Item.Node))
                    {
                        member = true;
                        return batch;
                    }
                return FolderAbove(row.Item.Node, row.IsFolder);
            }
            if (_folderEntries == 0) return null;
            for (string parent = ParentOf(row.Path); parent != null; parent = ParentOf(parent))
            {
                depth++;
                if (_byPath.TryGetValue(parent, out var entry) && entry.IsFolder && Covers(entry, row.IsFolder, depth)) return entry;
            }
            return null;
        }

        /// <summary>What takes a folder above this item, and the item with it.</summary>
        Entry FolderAbove(int node, bool isFolder)
        {
            var tree = _tree;
            int depth = 0;
            for (int n = tree.Parent[node]; n >= 0; n = n == tree.Root ? -1 : tree.Parent[n])
            {
                depth++;
                if (tree.Has(n, NodeFlags.Junction)) return null;   // nothing is taken through a linked folder
                if (_byNode.TryGetValue(n, out var entry) && Covers(entry, isFolder, depth)) return entry;
                foreach (var batch in _batches)
                    if (batch.HasFolders && batch.Holds(n) && Covers(batch, isFolder, depth) && (_rename ||
                        (_excluded.Count == 0 || !_excluded.Contains(tree.GetPath(n))) && (_copy || Safety.CanDelete(tree, n, out _)))) return batch;   // (a protected folder is not taken: what is in it goes by itself)
            }
            return null;
        }

        HashSet<string> _above;   // every folder one of the items to add is in
        int _indexed;

        bool HoldsTicked(string folder)
        {
            if (_above == null)
            {
                _above = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                _indexed = 0;
            }
            // During a batch the list only grows until Publish. Folded rows
            // can cause an extra check, never a missed child.
            while (_indexed < _entries.Count)
            {
                var entry = _entries[_indexed++];
                if (entry.Nodes == null)
                    for (string up = ParentOf(entry.Path); up != null && _above.Add(up); ) up = ParentOf(up);
            }
            return _above.Contains(folder);
        }

        bool Covers(Entry folder, bool isFolder, int depth) => !_rename ? folder.Blocked == null && !folder.Listed :
            AddedFolder.Takes(UseOf(folder), isFolder, depth);

        /// <summary>Delete and Copy / Move: the folder the tool's list already has this item with.</summary>
        string ListedAbove(string path)
        {
            if (_already.Count > 0)
                for (string parent = ParentOf(path); parent != null; parent = ParentOf(parent))
                    if (_already.Has(parent)) return parent;
            return null;
        }

        // Covered: the row is not among the items to add itself, but a folder there brings it in.
        (bool Marked, bool CanMark, string Note, bool Covered) StateOf(Row row)
        {
            string path = row.Path;
            bool listed = _already.Has(path);
            bool own = _byPath.ContainsKey(path);
            if (!_rename)
            {
                if (own) return (true, true, null, false);
                if (listed) return (false, false, _inList, false);
                if (ListedAbove(path) is string above) return (false, false, string.Format(Words.Get("Already listed under {0}"), ScanSet.ShortName(above)), false);
                var folder = Covering(row, out bool found);
                // (one of the search results goes with a folder that is another of them, whether it is ticked itself or not)
                if (found && FolderAbove(row.Item.Node, row.IsFolder) is Entry whole) (folder, found) = (whole, false);
                if (folder != null && !found) return (true, false, string.Format(Words.Get("Included with {0}"), folder.Name), true);
                if (row.Restriction != null) return (false, false, row.IsDrive ? null : Words.Get("Can’t be deleted"), false);
                // One of the search results taken whole: it can be left out of them.
                return found ? (!_excluded.Contains(path), true, null, true) : (false, true, null, false);
            }
            bool contentsOnly = row.IsFolder && (listed || row.Restriction != null);
            if (own) return (true, true, contentsOnly ? Words.Get("Contents only") : null, false);
            var by = Covering(row, out bool member);
            if (member)
            {
                if (listed && !row.IsFolder) return (false, false, _inList, false);
                return (!_excluded.Contains(path), true, contentsOnly ? Words.Get("Contents only") : null, true);
            }
            if (contentsOnly || listed) by = null;
            if (by != null)
            {
                bool skipped = _excluded.Contains(path);
                return (!skipped, true, string.Format(skipped ? Words.Get("Skipped from {0}") : Words.Get("Included with {0}"), by.Name), true);
            }
            if (listed) return (false, row.IsFolder, _inList, false);
            return (false, true, contentsOnly ? Words.Get("Contents only") : null, false);
        }

        void UpdateRows()
        {
            _above = null;
            if (_compact) return;   // the prompt for dropped items has no list to find in
            int marked = 0, markable = 0, seen = 0, count = _rows?.Count ?? 0;
            bool partly = false;
            void Update(Row row)
            {
                Shown(row);
                seen++;
                if (!row.CanMark) return;
                markable++;
                if (row.Marked) marked++;
                else if (row.Box == null) partly = true;
            }
            if (LongList)
            {
                // Only what was looked at is known row by row. The whole is ticked while it is among the items to add as one.
                _rows?.Each(Update);
                _wholeAdded = _batches.Count > 0 && _hits.TrueForAll(node => _batches.Exists(batch => batch.Holds(node)));
                MarkAll.IsEnabled = true;
                MarkAll.IsChecked = _wholeAdded && _excluded.Count == 0 ? true : _wholeAdded || marked > 0 || partly ? (bool?)null : false;
            }
            else
            {
                if (count > TickedOneByOne) _rows.Each(Update);   // (the others are asked when they come into view)
                else for (int i = 0; i < count; i++) Update(_rows[i]);
                if (seen < count) markable = Math.Max(markable, 1);
                MarkAll.IsEnabled = markable > 0;
                MarkAll.IsChecked = markable > 0 && marked == markable && seen == count ? true : marked > 0 || partly ? (bool?)null : false;
            }
            MarkAll.Visibility = LongList || markable > 0 ? Visibility.Visible : Visibility.Hidden;
            _allMarked = MarkAll.IsChecked == true;
            if (_hereRow == null)
            {
                AddHere.Visibility = Visibility.Collapsed;
                HereNote.Visibility = _rows?.Count > 0 && _rows[0].IsDrive && _rows[0].Barred ? Visibility.Visible : Visibility.Collapsed;
                HereNote.Text = Words.Get("Open a drive to choose items in it.");
                HereNote.ToolTip = null;
                return;
            }
            var here = Shown(_hereRow);
            AddHere.Visibility = here.CanMark ? Visibility.Visible : Visibility.Collapsed;
            AddHere.Content = Words.Get(here.IsDrive ? here.Marked ? "Don’t add this drive" : "Add this drive" : here.Marked ? "Don’t add this folder" : "Add this folder");
            AddHere.ToolTip = _rename && here.IsDrive ? Words.Get("Add the drive with what is in it. Then choose its files, its folders or both.") : here.ProtectionReason ?? here.Note ?? (_rename
                ? Words.Get("Add the open folder. Then choose whether its name, its files or its folders are renamed.")
                : Words.Get("Add the open folder with everything inside it."));
            HereNote.Visibility = here.CanMark ? Visibility.Collapsed : Visibility.Visible;
            HereNote.Text = here.IsDrive && here.Barred ? Words.Get("A whole drive can't be deleted. Choose items inside it.") : here.Note == null ? null : here.Name + ": " + here.Note;
            HereNote.ToolTip = here.NoteTip;
        }

        bool _allMarked, _wholeAdded;

        void MarkAll_Click(object sender, RoutedEventArgs e)
        {
            if (!LongList) Mark(_rows?.Cast<Row>() ?? Array.Empty<Row>(), !_allMarked, _rows?.Count ?? 0);
            else if (!_wholeAdded)
            {
                UpdateRows();   // (not ticked before it is among the items to add)
                AddWholeList();
            }
            else
            {
                if (_allMarked)
                {
                    // Only what is listed now: the rest of a longer list it was taken from stays.
                    var listed = new HashSet<int>(_hits);
                    foreach (var batch in _batches.ToArray())
                    {
                        var left = Array.FindAll(batch.Nodes, node => !listed.Contains(node));
                        if (left.Length == batch.Nodes.Length) continue;
                        Remove(batch.Path);
                        if (left.Length > 0) Put(new Entry(_tree, _version, left, Array.Exists(left, _tree.IsDir), "?results" + ++_batchesMade, Counted(left.Length, "item", "items"), batch.Where));
                    }
                }
                else TakeIn(node => _batches.Exists(batch => batch.Holds(node)));
                BasketChanged();
            }
        }

        // What was left out of a folder or of search results comes with them again.
        void TakeIn(Predicate<int> which) => _excluded.RemoveWhere(path => which(_tree.FindByPath(path)));

        // From a row's own check box or the Space key: when that row is one of several selected, they all follow.
        void MarkFrom(Row row, bool mark)
        {
            // A click on a row replaced during a search must not mark the new
            // files that happen to occupy the same places.
            if (_rows?.Made(row.Place) != row) return;
            if (Files.PickedCount < 2 || !Files.IsPicked(row.Place)) Mark(new[] { row }, mark);
            else if (LongList && Files.PickedCount == _rows.Count && mark != _allMarked) MarkAll_Click(null, null);   // (as one item, without a row for each)
            else Mark(Files.PickedPlaces().Select(place => _rows[place]), mark, Files.PickedCount);
        }

        void Mark(IEnumerable<Row> rows, bool mark, int count = 1)
        {
            if (!mark && !_rename) rows = rows.OrderBy(row => row.Path.Length);   // (a folder before what is in it, which goes with it)
            bool batch = count >= 128;
            int before = _byPath.Count;
            foreach (var row in rows)
            {
                var state = StateOf(row);
                if (!state.CanMark || state.Marked == mark) continue;
                string path = row.Path;
                if (_byPath.ContainsKey(path)) Remove(path, batch);
                else if (!state.Covered) Put(EntryFor(row), batch);
                else if (mark) _excluded.Remove(path);
                else _excluded.Add(path);   // it comes in with a folder: leave this one out
            }
            if (batch && (before != _byPath.Count || _entries.Count != _byPath.Count)) _entries.Publish(_byPath);
            BasketChanged();
        }
    }
}
