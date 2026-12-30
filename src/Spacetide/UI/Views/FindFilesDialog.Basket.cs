using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The items to add: what was ticked, typed, pasted or dropped, shown before anything is added. Delete takes a
    // folder with everything inside it. Rename renames each item on its own, so a rule says what a folder
    // stands for: its own name, the files inside, the folders inside, or any of these together. It is chosen on the
    // folder's row, or for all of them at once.
    internal sealed partial class FindFilesDialog
    {
        /// <summary>What Add hands to Rename or Delete.</summary>
        internal sealed class AddResult
        {
            /// <summary>Items of a scan, in the order they were added, each once.</summary>
            internal readonly List<(FileTree Tree, int Version, List<int> Nodes)> Scanned = new List<(FileTree, int, List<int>)>();
            /// <summary>Paths no scan in use holds: files, and folders added as themselves.</summary>
            internal string[] Items = new string[0];
            /// <summary>Copy: size and last change from the checks at Add. Zero dates need a separate check.</summary>
            internal (long Size, long Modified)[] Details;
            /// <summary>Delete: which of <see cref="Items"/> are folders.</summary>
            internal string[] Folders = new string[0];
            /// <summary>Rename: what each folder outside a scan gives from inside it, as the disk gave it when it was
            /// counted - every file, and the entries that join one by one, named by their place in the read. Rename
            /// adds from these: no path is put together for a row, and those folders are not read again.</summary>
            internal List<FolderPicks> Parts = new List<FolderPicks>();
            /// <summary>Rename: every folder read for the count. What <see cref="Items"/> names inside them is
            /// checked against these.</summary>
            internal List<FolderRead> Known = new List<FolderRead>();
            /// <summary>How many entries <see cref="Known"/> holds.</summary>
            internal long Held;
            /// <summary>Rename: the folders added, each with what of it is renamed.</summary>
            internal readonly List<AddedFolder> Chosen = new List<AddedFolder>();
            /// <summary>Rename: a folder's contents were asked for, and whether at every depth.</summary>
            internal bool UsesContents, Deep;

            /// <summary>Lets go of what was read from the disk, once the list holds it.</summary>
            internal void Release()
            {
                bool large = Held >= LargeRead;
                Parts = new List<FolderPicks>();
                Known = new List<FolderRead>();
                Items = new string[0];
                Held = 0;
                if (large) GiveBack();
            }
        }

        /// <summary>Rename: a typed, pasted or dropped folder that a scan the app holds knows to have this many
        /// entries below it, or this many folders, is counted from that scan while the items to add are put together,
        /// and brought up to date from the disk once Add is chosen. A smaller one is listed at once: that takes a moment, and the
        /// count is then what is there now, however old the scan.</summary>
        internal const int ScanCountEntries = 20_000, ScanCountFolders = 256;

        /// <summary>A read this large is given back to Windows as soon as it is let go: a folder of a million
        /// files takes well over 100 MB while it is counted and added, and none of it afterwards.</summary>
        internal const int LargeRead = 100_000;

        internal static Task GiveBack() => Task.Run(() =>
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
        });

        // What a folder outside a scan holds, as the disk gave it: the folder first, then (Deep) every folder
        // below it, in the order their files join the list.
        sealed class DiskFolder
        {
            internal List<FolderRead> Reads;
            internal bool Deep;
            internal long Entries;
        }

        // Such a folder while it is being listed.
        sealed class FolderReading
        {
            internal readonly CancellationTokenSource Stop = new CancellationTokenSource();
            internal bool Deep;
            internal long Found;
            internal Task<List<FolderRead>> Reads;
        }

        sealed class Entry : INotifyPropertyChanged
        {
            internal readonly Pick Scan;       // its Tree is null for a path no scan in use holds
            internal readonly string Blocked;  // why the item itself can't be renamed or deleted
            internal readonly bool Listed;
            internal readonly int[] Nodes;     // every match of a search, taken as one item; null for a single item
            internal readonly string Where;
            internal readonly bool HasFolders; // some of those matches are folders
            readonly BitArray _has;
            internal readonly object Gate;   // only folders can have a disk read in progress
            internal DiskFolder Disk;          // a folder listed from the disk, once its contents were asked for
            internal FolderReading Reading;    // while that goes on
            internal bool Borrowed;            // found in a scan the app holds for another location, not picked from the list
            internal bool Typed;               // typed, pasted or dropped: Delete reads it from the disk, as nobody saw it in a dated list
            internal FolderUse? Own { get; private set; }   // Rename: what this folder adds, when not what is chosen for all
            /// <summary>Rename: a folder or a drive, of which something is added: <see cref="Adds"/>, its own choice or the one for all.</summary>
            public bool Gives { get; }
            internal bool IsDrive { get; }
            internal FolderUse Adds { get; private set; }
            public string Path { get; }
            public bool IsFolder { get; }
            // A large selection may only ever show a handful of its rows.
            // Split their paths on demand, keeping the result when a row is recycled.
            string _name, _location;
            ItemSymbol _icon;
            public string Name => _name ??= ScanSet.ShortName(Path);
            public string Label { get; }
            public string Location => _location ??= ParentOf(Path) ?? "";
            /// <summary>Its path, and what a folder of a scan holds.</summary>
            public string Tip => IsFolder && Scan.Tree != null && Scan.Current ? Label + "\n" + Holding(Scan.Tree, Scan.Node) : Label;
            public ItemSymbol Icon => _icon ??= ItemSymbol.ForPath(Path, IsFolder);
            /// <summary>Rename: what is added from this folder, in words.</summary>
            public string Use { get; private set; }
            /// <summary>How large it is; in Rename how many items it adds.</summary>
            public string Size { get; private set; }
            public string Detail { get; private set; }
            public bool Warn { get; private set; }
            public bool HasDetail => !string.IsNullOrEmpty(Detail);
            public event PropertyChangedEventHandler PropertyChanged;

            internal Entry(FindFilesDialog owner, string path, bool folder, Pick scan, string blocked)
            {
                Path = path;
                IsFolder = folder;
                Scan = scan;
                Blocked = blocked;
                Listed = owner._already.Has(path);
                IsDrive = folder && ScanSet.IsDriveRoot(path);
                if (folder) Gate = new object();
                if (IsDrive) _name = LocationButton.DriveName(path);
                Label = path;
                if (scan.Tree != null) _icon = ItemSymbol.For(scan.Tree, scan.Node, path);
                Gives = owner._rename && folder;
            }

            /// <summary>Every match of a search as one item to add: no row and no object is made for each of them.</summary>
            internal Entry(FileTree tree, int version, int[] nodes, bool folders, string key, string name, string where)
            {
                Scan = new Pick(tree, tree.Root, version);
                Nodes = nodes;
                HasFolders = folders;
                _has = new BitArray(tree.Count);
                foreach (int node in nodes) _has[node] = true;
                Path = key;   // not a path: no file or folder can have this name
                _name = name;
                _location = Where = where;
                Label = name + " (" + where + ")";
                _icon = ItemSymbol.Results;
            }

            /// <summary>Whether this entry of the scan is one of the matches.</summary>
            internal bool Holds(int node) => _has != null && (uint)node < (uint)_has.Length && _has[node];

            /// <summary>The drive got another name.</summary>
            internal void NameAgain()
            {
                _name = LocationButton.DriveName(Path);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }

            /// <summary>Gives the folder a choice of its own, or (null) the one for all.</summary>
            internal void Choose(FolderUse? own) => Own = own;

            /// <param name="use">What is added from it now.</param>
            internal void Follow(FolderUse use)
            {
                string said = RenameView.Said(Adds = use);
                if (said == Use) return;
                Use = said;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Use)));
            }

            internal void Describe((string Detail, bool Warn, string Size) line)
            {
                string size = line.Size;
                if (line.Detail == Detail && line.Warn == Warn && size == Size) return;
                (Detail, Warn, Size) = (line.Detail, line.Warn, size);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
            }
        }

        sealed class Tally
        {
            internal readonly AddResult Result = new AddResult();
            internal readonly Dictionary<Entry, (string Detail, bool Warn)> Details = new Dictionary<Entry, (string, bool)>();
            /// <summary>Delete and Copy / Move: how large each is that gives something, as far as a scan or the disk said.</summary>
            internal readonly Dictionary<Entry, long> Bytes = new Dictionary<Entry, long>();
            /// <summary>Rename: how many items each folder adds.</summary>
            internal readonly Dictionary<Entry, int> Counts = new Dictionary<Entry, int>();
            internal bool SizesMissing;
            internal int Known;   // items counted
            internal bool FromScan;   // Rename: a large folder was counted from its scan, and is read once Add is chosen
        }

        sealed class TreeSet
        {
            internal List<int> Nodes;
            internal BitArray Taken;
            internal bool[] Listed;
            internal HashSet<int> Skip;
        }

        sealed class EntryList : ObservableCollection<Entry>
        {
            // For large selections the path index stays current while rows are
            // appended. Compact and update the bound list once at the end.
            internal void Append(Entry entry)
            {
                CheckReentrancy();
                Items.Add(entry);
            }

            internal void Publish(Dictionary<string, Entry> byPath)
            {
                // Skip removed rows and superseded copies of a pasted path in one pass.
                if (byPath.Count < Count)
                {
                    int keep = 0;
                    for (int i = 0; i < Count; i++)
                    {
                        var entry = Items[i];
                        if (byPath.TryGetValue(entry.Path, out var current) && current == entry) Items[keep++] = entry;
                    }
                    while (Count > keep) Items.RemoveAt(Count - 1);
                }
                OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
                OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
            }
        }

        readonly EntryList _entries = new EntryList();
        readonly Dictionary<string, Entry> _byPath = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, Entry> _byNode = new Dictionary<int, Entry>();   // the folders among them, in the scan in use
        readonly List<Entry> _batches = new List<Entry>();                         // the search results among them, of the scan in use
        readonly HashSet<string> _excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<FileTree, (int Version, bool[] Nodes)> _listedNodes = new Dictionary<FileTree, (int, bool[])>();
        readonly CancellationTokenSource _checking = new CancellationTokenSource();
        FolderUse _rule = FolderUse.Self;
        Tally _tally = new Tally();
        CancellationTokenSource _counting;
        Entry[] _counted = new Entry[0];
        readonly HashSet<string> _soughtScans = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int _folderEntries;
        bool _busy;

        internal AddResult Result { get; private set; }

        /// <summary>What is added from each folder, as it was last chosen here.</summary>
        internal FolderUse Rule => _rule;

#if TESTS
        /// <summary>What Add would take from the scan in use, or took.</summary>
        internal int[] Selected => (Result ?? _tally.Result).Scanned.Where(part => ReferenceEquals(part.Tree, _tree)).SelectMany(part => part.Nodes).ToArray();
#endif

        /// <summary>How many items are picked here and not added yet. (What was looked at and gives nothing to add is none.)</summary>
        internal int Unsaved => _compact || Result != null ? 0 : _tally.Known > 0 || _counting == null ? _tally.Known : _entries.Count;

        void Picked_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (_busy || !(e.OriginalSource is FrameworkElement { DataContext: Entry entry }) || entry.Nodes != null)
            { e.Handled = true; return; }
            var menu = new ContextMenu();
            if (entry.IsDrive) DriveNameDialog.AddItem(new PageMenu(menu.Items), _window, entry.Path);
            PathCopy.AddIgnore(menu, () => new[] { entry.Path }, ExclusionsChanged);
            Picked.ContextMenu = menu;
        }

        // A drive got another name: it is said in the list, in the way to the open folder and among the items to add.
        void DriveRenamed(string root, string label)
        {
            if (_closed) return;
            foreach (var entry in _entries)
                if (entry.IsDrive && PlaceFinder.SamePath(entry.Path, root)) entry.NameAgain();
            if (_compact) { if (_rename) FollowRule(); return; }
            _rows?.Each(row => row.Changes());
            ShowHere();
            if (_rename) FollowRule();
        }

        void Picked_Click(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is Button { DataContext: Entry entry } pressed)) return;
            if (Equals(pressed.Tag, "choose"))
            {
                ChooseFor(entry, pressed);
                return;
            }
            Remove(entry.Path);
            Problem(null);
            BasketChanged();
        }

        static readonly (string Label, FolderUse Flag, string Tip, string DriveTip)[] Choices =
        {
            ("The folder itself", FolderUse.Self, "Rename the folder. What is inside keeps its names.", null),
            ("Files inside", FolderUse.Files, "Rename the files directly in the folder.", "Rename the files at the top of the drive."),
            ("Folders inside", FolderUse.Folders, "Rename the folders directly in the folder.", "Rename the folders at the top of the drive."),
            ("Include subfolders", FolderUse.Deep, "Also take what is inside at every depth.", "Also take what is inside at every depth."),
        };

        const FolderUse Within = FolderUse.Files | FolderUse.Folders;

        bool _drivesOnly;
        bool _drivesAsked;   // it was chosen for drives alone: that then holds, also when it is nothing

        /// <summary>What is added from this folder: its own choice, or the one for all. A drive stands for what is in it, so of
        /// a choice that names only the folder itself its files are meant.</summary>
        FolderUse UseOf(Entry entry)
        {
            var use = entry.Own ?? _rule;
            if (!entry.IsDrive) return use;
            return entry.Own != null || _drivesAsked || (use & Within) != 0 ? use & ~FolderUse.Self : FolderUse.Files | FolderUse.Deep;
        }

        // What one folder adds, on its row.
        void ChooseFor(Entry entry, Button at) =>
            Ask(at, string.Format(Words.Get("What to add from {0}"), NameText.Shorter(entry.Name, 60)), entry.IsDrive, UseOf(entry), use => entry.Choose(use));

        // The same for every folder at once. Where they differ, what they have in common is ticked.
        void ForAll_Click(object sender, RoutedEventArgs e)
        {
            var gives = _entries.Where(entry => entry.Gives).ToArray();
            var now = Array.Exists(gives, entry => entry.Own != null) ? gives.Select(UseOf).Aggregate((a, b) => a & b)
                : _drivesOnly ? gives[0].Adds : _rule;
            Ask(ForAll, Words.Get(_drivesOnly ? "What to add from all drives" : "What to add from all folders"), _drivesOnly, now, use =>
            {
                (_rule, _drivesAsked) = (_drivesOnly ? use | _rule & FolderUse.Self : use, _drivesOnly);
                foreach (var entry in gives) entry.Choose(null);
            });
        }

        void Ask(Button at, string heading, bool drive, FolderUse use, Action<FolderUse> take) => ButtonMenu.Toggle(at, () =>
        {
            var menu = new ContextMenu();
            AutomationProperties.SetName(menu, heading);
            new PageMenu(menu.Items).Heading(heading);
            foreach (var (label, flag, tip, driveTip) in Choices)
            {
                if (drive && flag == FolderUse.Self) continue;
                var box = new MenuItem { Header = Words.Get(label), IsCheckable = true, IsChecked = use.HasFlag(flag), StaysOpenOnClick = true, ToolTip = Words.Get(drive ? driveTip : tip) };
                box.Click += (s, e) =>
                {
                    take(use = box.IsChecked ? use | flag : use & ~flag);
                    CanGoDeep();
                    BasketChanged();
                };
                menu.Items.Add(box);
            }
            // (the last one says how deep the two before it go)
            void CanGoDeep() => ((MenuItem)menu.Items[menu.Items.Count - 1]).IsEnabled = (use & Within) != 0;
            CanGoDeep();
            return menu;
        });

        // ------------------------------------------------------------------ what is in it

        Entry EntryFor(string path, bool folder)
        {
            if (!folder && _tree == null) return new Entry(this, path, false, default, null);
            foreach (var tree in HeldScans(folder))
            {
                int node = tree.FindByPath(path);
                if (node < 0 || !tree.IsAlive(node) || tree.IsDir(node) != folder) continue;
                var row = NewRow(new Pick(tree, node, tree.Version), 0);
                return new Entry(this, row.Path, folder, row.Item, row.Restriction) { Borrowed = !ReferenceEquals(tree, _tree), Typed = !_copy };
            }
            return new Entry(this, path, folder, default, DiskRestriction(path, folder));
        }

        // The scans an item may be found in: the one in use, then - for a folder added to Rename - those the app
        // holds for other locations, newest first: Explore's, and what a tool scanned. So a folder that is typed,
        // pasted or dropped is known without the disk being read: whether it may be renamed, and how much a large
        // one holds. Nobody picked it from a dated list, so what joins Rename from inside it is always what the
        // disk holds when it is added (Count); of a large one only the folders that changed since the scan are
        // read then. Delete reviews a path no scan in use holds on the disk itself, and
        // a file is always checked there. A scan still being made is left alone.
        IEnumerable<FileTree> HeldScans(bool folder)
        {
            if (_tree != null) yield return _tree;
            if (!_rename || !folder) yield break;
            var state = AppState.I;
            var others = new List<FileTree>();
            if (state.Tree != null) others.Add(state.Tree);
            foreach (var tree in state.Trees.Values)
                if (!others.Contains(tree)) others.Add(tree);
            others.Sort((a, b) => b.ScannedAt.CompareTo(a.ScannedAt));
            foreach (var tree in others)
                if (!ReferenceEquals(tree, _tree) && tree.LiveSession == null) yield return tree;
        }

        // (what the filter found in another scan is taken like a path that was pasted: nobody chose that scan. So are a drive or
        // a folder listed from the disk that Rename adds: a scan may know what they hold)
        Entry EntryFor(Row row) => (row.Scanned ? row.Item.Tree != _tree : _rename && row.IsFolder)
            ? EntryFor(row.Path, row.IsFolder) : new Entry(this, row.Path, row.IsFolder, row.Item, row.Restriction);

        /// <summary>Rename: finds the folders again whose scan has changed since, and with <paramref name="unknown"/> those that no
        /// scan had. What was read from the disk for one stays.</summary>
        /// <returns>Whether there were any.</returns>
        bool FindAgain(bool unknown)
        {
            bool any = false;
            for (int i = 0; i < _entries.Count; i++)
            {
                var entry = _entries[i];
                if (entry.Nodes != null || !entry.IsFolder ||
                    (entry.Scan.Tree != null ? !entry.Borrowed || entry.Scan.Current : !unknown || entry.Disk != null || PlaceFinder.Held(entry.Path).Tree == null)) continue;
                var fresh = EntryFor(entry.Path, true);
                fresh.Choose(entry.Own);
                fresh.Follow(entry.Adds);
                fresh.Disk = entry.Disk;
                _entries[i] = _byPath[entry.Path] = fresh;
                any = true;
            }
            return any;
        }

        // The saved scans of drives and large folders that no open scan has: with them the disk need not be gone through folder by
        // folder. A folder that is listed in a moment is not worth opening one.
        async void SeekScans(Entry[] entries)
        {
            var unknown = Array.FindAll(entries, entry => entry.Nodes == null && entry.Scan.Tree == null && NeedsAll(entry) && entry.Disk == null && _soughtScans.Add(entry.Path));
            foreach (bool drives in new[] { true, false })
            {
                var places = Array.FindAll(unknown, entry => entry.IsDrive == drives);
                if (places.Length == 0) continue;
                if (!drives) await Task.Delay(500);
                places = Array.FindAll(places, entry => entry.Disk == null && _byPath.TryGetValue(entry.Path, out var now) && now == entry);
                if (_closed || places.Length == 0) continue;
                if (await PlaceFinder.OpenSaved(Array.ConvertAll(places, entry => entry.Path), Look)) Look();
            }

            void Look()
            {
                if (!_closed && !_busy && FindAgain(unknown: true)) BasketChanged();
            }
        }

        static bool NeedsAll(Entry entry) => (entry.Adds & Within) != 0 && entry.Adds.HasFlag(FolderUse.Deep);

        void ExclusionsChanged()
        {
            var rules = IgnoredPaths.Current;
            // Filtered scans preserve node numbers. Keep unrelated matches and recalculate
            // folder restrictions, including folders that now contain an ignored item.
            var previous = _tree;
            _tree = rules.Apply(previous);
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var entry = _entries[i];
                if (rules.Hides(entry.Path)) { Remove(entry.Path); continue; }
                Entry fresh;
                if (entry.Nodes != null)
                {
                    var tree = entry.Scan.Tree == previous ? _tree : rules.Apply(entry.Scan.Tree);
                    if (tree == entry.Scan.Tree) continue;
                    var nodes = entry.Nodes.Where(tree.IsAlive).ToArray();
                    if (nodes.Length == 0) { Remove(entry.Path); continue; }
                    fresh = new Entry(tree, tree.Version, nodes, nodes.Any(tree.IsDir), entry.Path,
                        Counted(nodes.Length, "matching item", "matching items"), entry.Where);
                }
                else
                {
                    fresh = EntryFor(entry.Path, entry.IsFolder);
                    fresh.Choose(entry.Own);
                }
                _entries[i] = _byPath[entry.Path] = fresh;
            }
            BasketChanged();
            if (!_compact) Load(Source);
        }

        bool Hidden(Entry entry)
        {
            if (!IgnoredPaths.Current.Hides(entry.Path)) return false;
            Problem(IgnoredPaths.Reason);
            return true;
        }

        internal void IncludeFolder(string path, FolderUse? use = null)
        {
            var entry = EntryFor(path, true);
            entry.Choose(use);
            Put(entry);
            BasketChanged();
        }

        string PutPaths(IList<(string Path, bool Folder)> paths)
        {
            string last = null;
            bool batch = paths.Count >= 128;
            try
            {
                foreach (var (path, folder) in paths)
                {
                    if (path == null) continue;
                    Put(EntryFor(path, folder), batch);
                    last = path;
                }
                return last;
            }
            finally { if (batch && last != null) _entries.Publish(_byPath); }
        }

        void Put(Entry entry, bool batch = false)
        {
            if (Hidden(entry)) return;
            if (!batch || _folderEntries > 0) Remove(entry.Path, batch);
            if (entry.Nodes == null)
            {
                // A folder taken whole brings in what it covers. Items under it that were picked one by one are taken
                // into it, so they read "Included with" the folder instead of a second check beside it; and an item a
                // picked folder already brings in is not put beside it again.
                if (CoveringFolder(entry.Path, entry.IsFolder) != null) return;
                // With many folders, check the parent index before walking the list.
                if (entry.IsFolder && (!_rename || (UseOf(entry) & Within) != 0) &&
                    (!batch || _folderEntries < 4 || entry.Path.EndsWith("\\", StringComparison.Ordinal) || HoldsTicked(entry.Path)))
                {
                    string prefix = entry.Path.TrimEnd('\\') + "\\";
                    // Only direct children need a different decision from descendants.
                    // When a whole selection folds into its parent, compact it once.
                    var covered = _byPath.Values.Where(inner => inner.Nodes == null && inner.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                        Covers(entry, inner.IsFolder, inner.Path.IndexOf('\\', prefix.Length) < 0 ? 1 : 2)).ToArray();
                    bool compact = batch || covered.Length >= 128;
                    foreach (var inner in covered)
                    {
                        Remove(inner.Path, compact);
                        _excluded.Remove(inner.Path);
                    }
                    if (compact && !batch) _entries.Publish(_byPath);
                }
            }
            _byPath[entry.Path] = entry;
            if (batch) _entries.Append(entry);
            else _entries.Add(entry);
            if (entry.IsFolder) _folderEntries++;   // before BasketChanged recounts, for the next item of a drop
        }

        // The picked folder that brings this path in, if one does.
        Entry CoveringFolder(string path, bool isFolder)
        {
            if (_folderEntries == 0) return null;
            int depth = 0;
            for (string parent = ParentOf(path); parent != null; parent = ParentOf(parent))
            {
                depth++;
                if (_byPath.TryGetValue(parent, out var folder) && folder.Nodes == null && folder.IsFolder && Covers(folder, isFolder, depth)) return folder;
            }
            return null;
        }

        void Remove(string path, bool batch = false)
        {
            if (batch) { _byPath.Remove(path); return; }
            if (!_byPath.TryGetValue(path, out var entry)) return;
            _byPath.Remove(path);
            _entries.Remove(entry);
        }

        void ClearBasket()
        {
            _entries.Clear();
            _byPath.Clear();
            _excluded.Clear();
            Problem(null);
            BasketChanged();
        }

        // After a scan is read or read again, each item is found in it by its path. One the scan does not hold
        // stays as a path, and is checked on the disk when it is added.
        // outdated: the scan this one replaces, when the location was read again.
        void Rebind(FileTree outdated)
        {
            bool dropped = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var entry = _entries[i];
                if (entry.Nodes != null)
                {
                    // Search results name entries of one scan, so they go when that scan is replaced.
                    if (entry.Scan.Current && !ReferenceEquals(entry.Scan.Tree, outdated)) continue;
                    _byPath.Remove(entry.Path);
                    _entries.RemoveAt(i);
                    dropped = true;
                    continue;
                }
                if (entry.Scan.Tree != null && entry.Scan.Current && !ReferenceEquals(entry.Scan.Tree, _tree) &&
                    !ReferenceEquals(entry.Scan.Tree, outdated) && _tree.FindByPath(entry.Path) < 0) continue;
                var fresh = EntryFor(entry.Path, entry.IsFolder);
                fresh.Choose(entry.Own);
                _byPath[fresh.Path] = fresh;
                _entries[i] = fresh;
            }
            if (dropped) Problem(Words.Get("The location was scanned again. Search again to add those results."));
            BasketChanged();
        }

        void BasketChanged()
        {
            if (_rename) FindAgain(unknown: false);
            _byNode.Clear();
            _batches.Clear();
            _folderEntries = 0;
            foreach (var entry in _entries)
            {
                if (entry.Nodes != null)
                {
                    if (entry.HasFolders) _folderEntries++;
                    if (ReferenceEquals(entry.Scan.Tree, _tree) && entry.Scan.Current) _batches.Add(entry);
                    continue;
                }
                if (!entry.IsFolder) continue;
                _folderEntries++;
                if (_tree == null) continue;
                int node = ReferenceEquals(entry.Scan.Tree, _tree) && entry.Scan.Current ? entry.Scan.Node : NodeAt(entry.Path);
                if (node >= 0) _byNode[node] = entry;
            }
            // An item left out of a folder is remembered only while that folder still brings it in.
            if (_excluded.Count > 0)
                _excluded.RemoveWhere(path =>
                {
                    for (string parent = ParentOf(path); parent != null; parent = ParentOf(parent))
                        if (_byPath.TryGetValue(parent, out var folder) && folder.IsFolder) return false;
                    if (_batches.Count == 0) return true;
                    // Or search results do: the item is one of them, or is below a folder that is.
                    for (int node = _tree.FindByPath(path); node >= 0; node = node == _tree.Root ? -1 : _tree.Parent[node])
                        foreach (var batch in _batches)
                            if (batch.Holds(node)) return false;
                    return true;
                });
            bool empty = _entries.Count == 0;
            PickedHead.Visibility = _compact ? Visibility.Collapsed : Visibility.Visible;
            Whole.Clear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            DropHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            if (_rename) FollowRule();
            else WholeFolders.Visibility = _folderEntries > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateRows();
            Recount();
        }

        // Each folder says on its row what it adds, and is asked there. With more of them, the line over the list says it for
        // all and changes all; so do folders found by a search, which have no rows.
        void FollowRule()
        {
            var gives = _entries.Where(entry => entry.Gives).ToArray();
            bool results = _batches.Count > 0 || _entries.Any(entry => entry.Nodes != null && entry.HasFolders);
            _drivesOnly = gives.Length > 0 && !results && Array.TrueForAll(gives, entry => entry.IsDrive);
            // chosen one by one and all alike: it is what is chosen for all, also for the next one
            if (!results && Array.Exists(gives, entry => entry.Own != null) && gives.Select(UseOf).Distinct().Count() == 1)
            {
                (_rule, _drivesAsked) = (_drivesOnly ? UseOf(gives[0]) | _rule & FolderUse.Self : UseOf(gives[0]), Array.Exists(gives, entry => entry.IsDrive));
                foreach (var entry in gives) entry.Choose(null);
            }
            foreach (var entry in gives) entry.Follow(UseOf(entry));
            AllFolders.Visibility = _folderEntries > 0 && (results || gives.Length > 1) ? Visibility.Visible : Visibility.Collapsed;
            AllLabel.Text = Words.Get(_drivesOnly ? "All drives" : "All folders");
            ForAllText.Text = Array.Exists(gives, entry => entry.Own != null) ? Words.Get("Different choices") : RenameView.Said(_drivesOnly ? gives[0].Adds : _rule);
        }

        // ------------------------------------------------------------------ paths typed, pasted or dropped

        void DragItems(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Effects = _busy ? DragDropEffects.None : DragDropEffects.Copy;
            e.Handled = true;
        }

        void DropItems(object sender, DragEventArgs e)
        {
            if (!(FileDrop.Read(e.Data) is string[] paths)) return;
            e.Handled = true;
            TakePaths(paths);
        }

        void Problem(string text) => Whole.Say(text);

        IInputElement _typedIn;

        void Busy(bool busy)
        {
            if (busy) _typedIn = IsKeyboardFocusWithin ? Keyboard.FocusedElement : null;
            _busy = busy;
            IsEnabled = !busy;
            UpdateAdd();
            if (!busy && !_closed) _typedIn?.Focus();   // (what is switched off loses the keyboard)
        }

        internal static (string Path, bool Folder) Inspect(string path)
        {
            static bool IsFolder(string full)
            {
                if (!WslSessions.CanRead(full)) throw new IOException(string.Format(ScanUnavailableException.NotThere, full));
                return (File.GetAttributes(Organizer.Long(full)) & FileAttributes.Directory) != 0;
            }
            // (as it was given first: what is dropped can end in a space, which typing puts there by mistake)
            try
            {
                string full = CopyPlan.Full(path);
                return (full, IsFolder(full));
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException) { }
            try
            {
                string full = ScanEngine.NormalizePath(path);
                return (full, IsFolder(full));
            }
            catch (Exception ex) { throw new IOException(string.Format(Words.Get("Couldn't open {0}. Check the path and try again."), path), ex); }
        }

        internal static (string Path, bool Folder)[] InspectPaths(IList<string> paths, CancellationToken token, AddResult adding = null)
            => CheckPaths(paths, token, dropped: false, adding).Found;

        // A file-only drop can go straight to the preview. Otherwise keep input order,
        // checking only the exceptions individually. A direct drop keeps a missing
        // item as a row. In the picker it is reported instead.
        internal static (List<FolderRead> Reads, (string Path, bool Folder)[] Found) CheckPaths(IList<string> paths,
            CancellationToken token, bool dropped, AddResult adding = null, (long Size, long Modified)[] details = null)
        {
            var inspect = paths.Count >= 256 ? new HashSet<string>(StringComparer.Ordinal) : null;
            var reads = inspect != null ? RenameList.DroppedFiles(paths, token, inspect, namesOnly: !dropped && adding == null, details: details) : null;
            if (dropped && reads != null && inspect.Count == 0) return (reads, null);
            var found = new (string Path, bool Folder)[paths.Count];
            int expanded = 0;
            void One(int i)
            {
                token.ThrowIfCancellationRequested();
                string path = paths[i];
                bool listed = reads != null && (inspect.Count == 0 || !inspect.Contains(path));
                if (dropped)
                {
                    try
                    {
                        string full = CopyPlan.Full(path);
                        found[i] = (full, (!listed || full != path) && WslSessions.CanRead(full) && Directory.Exists(Organizer.Long(full)));
                    }
                    catch { found[i] = (path, false); }
                }
                else
                {
                    // A directory listing suffices for an ordinary file if Windows
                    // does not expand its path (for example a short name).
                    if (listed)
                    {
                        try
                        {
                            if (CopyPlan.Full(path) == path) { found[i] = (path, false); return; }
                        }
                        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException) { }
                        if (details != null) details[i] = default;   // only exact, fully checked names can carry their size and date
                        Interlocked.Exchange(ref expanded, 1);
                    }
                    try { found[i] = Inspect(path); }
                    catch (IOException) { }   // missing, left blank
                }
            }
            if (paths.Count < 16)
                for (int i = 0; i < paths.Count; i++) One(i);
            else Parallel.For(0, paths.Count, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = 4 }, One);
            // Partial lists and preliminary checks never supply preview metadata.
            if (adding != null && reads != null && inspect.Count == 0 && expanded == 0)
            {
                adding.Known = reads;
                foreach (var read in reads) adding.Held += read.Entries.Count;
            }
            return (null, found);
        }

        /// <summary>Takes these paths among the items to add. One that is not there is named, and changes nothing.</summary>
        /// <param name="show">Typed or pasted: where the last of them is in this location, the list opens there.</param>
        async void TakePaths(IEnumerable<string> paths, bool show = false)
        {
            if (_busy) return;
            var items = paths as IList<string> ?? paths.ToArray();
            foreach (string path in items)
                if (Places.Unavailable(_locations, path) is string why) { Problem(Words.Get(why)); return; }
            Busy(true);
            string last = null, trouble = null;
            try
            {
                var token = _checking.Token;
                using var loading = Loading.Begin(_window, Words.Get("Checking paths"), report: false, delayBar: true);
                var missing = new List<string>();
                var found = await Task.Run(() =>
                {
                    var there = InspectPaths(items, token);
                    for (int i = 0; i < there.Length; i++)
                        if (there[i].Path == null) missing.Add(items[i]);
                    return there;
                }, token);
                if (_closed) return;
                if (missing.Count > 0) trouble = string.Format(Words.Get("Couldn't open {0}. Check the path and try again."), string.Join(", ", missing));
                last = PutPaths(found);
                if (last != null) BasketChanged();
            }
            catch (Exception ex) { trouble = CopyStatus.Sentence(ex.Message); }
            finally { Busy(false); }
            if (_closed) return;
            if (last == null && PickFrame.PathsIn(Names.Text) != null) Empty.Text = "";   // (it said to press Enter)
            if (last != null && show && !_compact) Reveal(last);
            Problem(trouble);
        }

        // ------------------------------------------------------------------ what Add will take

        static IEnumerable<int> FolderItems(FileTree tree, int folder, int version, bool files, bool folders, bool deep, CancellationToken token)
        {
            var pending = new Stack<int>();
            if (!tree.Has(folder, NodeFlags.Junction)) pending.Push(folder);
            while (pending.Count > 0)
            {
                int root = pending.Pop();
                foreach (int node in tree.Children(root))
                {
                    token.ThrowIfCancellationRequested();
                    if (tree.Version != version) yield break;
                    if (!tree.IsAlive(node) || tree.Has(node, NodeFlags.Virtual | NodeFlags.Metadata)) continue;
                    bool isFolder = tree.IsDir(node);
                    if (isFolder ? folders : files) yield return node;
                    if (deep && isFolder && !tree.Has(node, NodeFlags.Junction)) pending.Push(node);
                }
            }
        }

        // Only folders need their paths built to be checked, and many are checked on all cores.
        HashSet<int> BlockedFolders(FileTree tree, List<int> folders, CancellationToken token)
        {
            var blocked = new bool[folders.Count];
            void Check(int i)
            {
                token.ThrowIfCancellationRequested();
                int node = folders[i];
                blocked[i] = RenameView.FolderRestriction(tree, node, tree.GetPath(node), _renameFolderRestriction) != null;
            }
            if (folders.Count < 256)
                for (int i = 0; i < folders.Count; i++) Check(i);
            else Parallel.For(0, folders.Count, new ParallelOptions { CancellationToken = token }, Check);
            HashSet<int> found = null;
            for (int i = 0; i < folders.Count; i++)
                if (blocked[i]) (found ??= new HashSet<int>()).Add(folders[i]);
            return found;
        }

        // The tool's own list, as entries of this scan: looked up once per scan, not once per item of a folder.
        bool[] ListedNodes(FileTree tree, CancellationToken token)
        {
            if (_already.Count == 0) return null;
            lock (_listedNodes)
                if (_listedNodes.TryGetValue(tree, out var known) && known.Version == tree.Version) return known.Nodes;
            int version = tree.Version;
            var nodes = _already.In(tree, token);
            lock (_listedNodes) _listedNodes[tree] = (version, nodes);
            return nodes;
        }

        // Which entries of a scan SpaceTide will not delete. Each needs its path, so many are checked on all cores.
        static bool[] Kept(FileTree tree, int[] nodes, CancellationToken token)
        {
            var kept = new bool[nodes.Length];
            void Check(int i)
            {
                token.ThrowIfCancellationRequested();
                kept[i] = !Safety.CanDelete(tree, nodes[i], out _);
            }
            if (nodes.Length < 256)
                for (int i = 0; i < nodes.Length; i++) Check(i);
            else Parallel.For(0, nodes.Length, new ParallelOptions { CancellationToken = token }, Check);
            return kept;
        }

        // The line under search results taken whole.
        static (string Detail, bool Warn) Batch(int added, int existing, int skipped, int kept, string why)
        {
            string text = added == 0 ? Words.Get("Nothing to add") : added == 1 ? Words.Get("Adds 1 item") : string.Format(Words.Get("Adds {0} items"), added.ToString("N0"));
            if (existing > 0) text += ", " + string.Format(Words.Get("{0} already in list"), existing.ToString("N0"));
            if (skipped > 0) text += ", " + string.Format(Words.Get("{0} skipped"), skipped.ToString("N0"));
            if (kept > 0) text += ", " + string.Format(why, kept.ToString("N0"));
            return (text, added == 0);
        }

        // What a folder outside a scan holds: listed from the disk once and kept while the folder waits among
        // the items to add. Asked for again, with or without its subfolders, it is not read again. The read goes on while
        // other items are added or taken out: what ends it is that nobody needs it anymore (StopReads).
        List<FolderRead> DiskReads(Entry entry, bool deep, CancellationToken token)
        {
            FolderReading reading;
            lock (entry.Gate)
            {
                token.ThrowIfCancellationRequested();
                if (entry.Disk is { } held && (held.Deep || !deep)) return held.Reads;
                reading = entry.Reading;
                if (reading == null || reading.Stop.IsCancellationRequested || deep && !reading.Deep)
                {
                    reading?.Stop.Cancel();
                    entry.Reading = reading = new FolderReading { Deep = deep };
                    var its = reading;
                    its.Reads = Task.Run(() => Read(its));
                    // One that is stopped, or fails once nobody waits for it, is no error of the program.
                    _ = its.Reads.ContinueWith(done => done.Exception, TaskContinuationOptions.OnlyOnFaulted);
                }
            }
            Task.WaitAny(new Task[] { reading.Reads }, token);
            return reading.Reads.GetAwaiter().GetResult();

            List<FolderRead> Read(FolderReading its)
            {
                List<FolderRead> reads = null;
                try { reads = RenameList.ReadWhole(entry.Path, its.Deep, _renameFileProtection, its.Stop.Token, count => Interlocked.Add(ref its.Found, count)); }
                finally
                {
                    long size = 0;
                    if (reads != null)
                        foreach (var read in reads) size += read.Entries.Count;
                    lock (entry.Gate)
                        if (entry.Reading == its)
                        {
                            entry.Reading = null;
                            if (reads != null && !_closed) entry.Disk = new DiskFolder { Reads = reads, Deep = its.Deep, Entries = size };
                        }
                }
                return reads;
            }
        }

        // Ends the reads of folders that were taken out, or whose contents are no longer wanted. The count that asked for them has ended.
        void StopReads(Entry[] wanted)
        {
            HashSet<Entry> still = null;
            foreach (var entry in _counted)
                if (entry.Reading is { } reading && !((still ??= new HashSet<Entry>(wanted)).Contains(entry) && (entry.Adds & Within) != 0 && (NeedsAll(entry) || !reading.Deep)))
                    lock (entry.Gate) entry.Reading?.Stop.Cancel();
            _counted = wanted;
        }

        // How much of what these hold was listed from the disk so far.
        static long ReadOf(Entry[] entries)
        {
            long read = 0;
            foreach (var entry in entries)
                if (entry.Disk is { } disk) read += disk.Entries;
                else if (entry.Reading is { } reading) read += Interlocked.Read(ref reading.Found);
            return read;
        }

        // What of a scan stands in these folders themselves.
        static IEnumerable<int> ItemsOf(FileTree tree, List<int> here, bool files, bool folders, CancellationToken token)
        {
            foreach (int folder in here)
            {
                token.ThrowIfCancellationRequested();
                foreach (int node in tree.Children(folder))
                    if (tree.IsAlive(node) && !tree.Has(node, NodeFlags.Virtual | NodeFlags.Metadata) && (tree.IsDir(node) ? folders : files)) yield return node;
            }
        }

        // exact: Add was chosen. A folder that was counted from a scan held for another location is what the disk has
        // now, like the smaller ones were at once: where Windows says in which of its folders something happened since the
        // scan, only these are read, else all of them.
        Tally Count(Entry[] entries, FolderUse rule, string[] excluded, CancellationToken token, Action<int> found = null, bool exact = false)
        {
            var tally = new Tally();
            var result = tally.Result;
            // Individual files outside a scan cannot contain one another. The basket
            // already has each path once, so no sets of folders or paths are needed.
            if (_rename && Array.TrueForAll(entries, e => !e.IsFolder && e.Nodes == null && e.Scan.Tree == null))
            {
                var paths = new string[entries.Length];
                foreach (var entry in entries)
                {
                    token.ThrowIfCancellationRequested();
                    if (entry.Listed) tally.Details[entry] = (Words.Get("Already in list"), false);
                    else if (entry.Blocked == null) paths[tally.Known++] = entry.Path;
                }
                if (paths.Length != tally.Known) Array.Resize(ref paths, tally.Known);
                result.Items = paths;
                result.Deep = rule.HasFlag(FolderUse.Deep) && (rule & (FolderUse.Files | FolderUse.Folders)) != 0;
                return tally;
            }
            var items = new List<string>();
            var folderPaths = new List<string>();
            var sets = new Dictionary<FileTree, TreeSet>();
            // Folders outside a scan (Rename): the paths taken one by one, the folders already read, the items
            // left out, and the folders whose files are taken one by one because some are left out or already taken.
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var readPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var skip = new HashSet<string>(excluded, StringComparer.OrdinalIgnoreCase);
            var singles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var filesFrom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);     // folders whose files were given
            var foldersFrom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // folders whose folders were given
            var ownIn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);         // folders holding an item given as itself
            var onDisk = new List<(Entry Entry, bool WantSelf, bool Own, bool Files, bool Dirs, bool Deep, List<FolderRead> Changed, (int Inside, int Existing, int Skipped, int Above) Same)>();
            var order = new List<int>();
            var few = new string[12];
            // An item given as itself, so that the folder it is in does not give it a second time.
            void Itself(string path)
            {
                seen.Add(path);
                if (ParentOf(path) is string parent) ownIn.Add(parent.Length > 3 ? parent.TrimEnd('\\') : parent);
            }
            // Whether two of the entries picked are one name to Windows: a folder that tells capitals apart can hold both.
            bool Twins(List<FolderEntry> entriesHere)
            {
                int n = order.Count;
                if (n > few.Length)
                {
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (int k in order)
                        if (!names.Add(entriesHere[k].Name)) return true;
                    return false;
                }
                for (int a = 0; a < n; a++)
                {
                    string name = few[a] = entriesHere[order[a]].Name;
                    for (int b = 0; b < a; b++)
                        if (few[b].Length == name.Length && string.Equals(few[b], name, StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            }
            var logical = Core.Organize.Organizer.LogicalComparer.Instance;
            foreach (string path in excluded)
                if (ParentOf(path) is string parent) singles.Add(parent.Length > 3 ? parent.TrimEnd('\\') : parent);
            foreach (var entry in entries)
                if (entry.Nodes == null && !entry.IsFolder && ParentOf(entry.Path) is string parent)
                    singles.Add(parent.Length > 3 ? parent.TrimEnd('\\') : parent);
            // What a folder adds: its own choice, or the one for all.
            (bool Self, bool Files, bool Dirs, bool Deep) Use(Entry entry)
            {
                var use = entry.Nodes != null ? rule : entry.Adds;
                bool f = use.HasFlag(FolderUse.Files), d = use.HasFlag(FolderUse.Folders);
                return (use.HasFlag(FolderUse.Self), f, d, use.HasFlag(FolderUse.Deep) && (f || d));
            }

            TreeSet SetFor(Pick pick, bool expanding)
            {
                if (!sets.TryGetValue(pick.Tree, out var set))
                {
                    sets[pick.Tree] = set = new TreeSet { Nodes = new List<int>(), Taken = new BitArray(pick.Tree.Count) };
                    result.Scanned.Add((pick.Tree, pick.Version, set.Nodes));
                }
                if (expanding && set.Skip == null)
                {
                    set.Listed = ListedNodes(pick.Tree, token);
                    set.Skip = new HashSet<int>();
                    foreach (string path in excluded)
                    {
                        int node = pick.Tree.FindByPath(path);
                        if (node >= 0) set.Skip.Add(node);
                    }
                }
                return set;
            }

            // What a scanned folder gives from inside it, by its rule. above: how much of it another item gave already.
            int Inside(TreeSet set, FileTree tree, IEnumerable<int> items, bool dirs, ref int existing, ref int skipped, ref int above)
            {
                var found = new List<int>();
                var check = dirs ? new List<int>() : null;
                foreach (int inner in items)
                {
                    if (set.Taken[inner]) { above++; continue; }
                    if (set.Listed != null && set.Listed[inner]) existing++;
                    else if (set.Skip.Contains(inner)) skipped++;
                    else
                    {
                        found.Add(inner);
                        if (check != null && tree.IsDir(inner)) check.Add(inner);
                    }
                }
                var blocked = check == null || check.Count == 0 ? null : BlockedFolders(tree, check, token);
                int inside = 0;
                foreach (int inner in found)
                {
                    if (blocked != null && blocked.Contains(inner)) continue;
                    set.Taken[inner] = true;
                    set.Nodes.Add(inner);
                    inside++;
                }
                return inside;
            }

            // What a folder outside a scan gives from inside it, by its rule. The folder is listed from the disk
            // here, once: that read is counted now and handed to Rename, which adds from it and reads nothing again.
            // above: how many of its folders another item gave already.
            // changed: those of its folders that are read again, where the others are as its scan has them.
            int InsideDisk(Entry entry, List<FolderRead> changed, bool files, bool dirs, bool deep, ref int existing, ref int skipped, ref int above)
            {
                var rules = IgnoredPaths.Current;
                var reads = changed ?? DiskReads(entry, deep, token);
                int take = deep ? reads.Count : Math.Min(1, reads.Count), inside = 0;
                for (int r = 0; r < take; r++)
                {
                    token.ThrowIfCancellationRequested();
                    var read = reads[r];
                    if (rules.Hides(read.Path)) continue;
                    // A folder gives its files once and its folders once, whichever items ask for them.
                    bool takeFiles = files && filesFrom.Add(read.Path), takeDirs = dirs && foldersFrom.Add(read.Path);
                    if (!takeFiles && !takeDirs)
                    {
                        above++;
                        continue;
                    }
                    if (readPaths.Add(read.Path))
                    {
                        result.Known.Add(read);
                        result.Held += read.Entries.Count;
                    }
                    var at = new RenameFolder { Path = read.Path };
                    bool single = singles.Contains(read.Path) || rules.Below(read.Path);
                    bool listed = _already.HasIn(read.Path);   // only then is a path built per file
                    var entriesHere = read.Entries;
                    order.Clear();
                    for (int k = 0; k < entriesHere.Count; k++)
                    {
                        if ((k & 4095) == 0) token.ThrowIfCancellationRequested();
                        bool folder = entriesHere[k].IsFolder;
                        if (folder ? !takeDirs : !takeFiles) continue;
                        if (folder || single) order.Add(k);
                        // A file of a folder taken whole is only counted: its path is built just to see whether
                        // the list has it already.
                        else if (listed && _already.Has(at.PathOf(entriesHere[k].Name))) existing++;
                        else inside++;
                    }
                    // What is added one by one joins the list as File Explorer shows it: folders first, IMG2 before IMG10.
                    int Compare(int a, int b) => entriesHere[a].IsFolder != entriesHere[b].IsFolder ? (entriesHere[a].IsFolder ? -1 : 1)
                        : logical.Compare(entriesHere[a].Name, entriesHere[b].Name);
                    // One unticked file can turn a whole folder into individual picks.
                    // Preserve the original sort's tie order for names Windows calls equal.
                    if (order.Count >= ParallelSort.Min)
                    {
                        bool Ordered(int[] sorted) => ParallelSort.Ordered(0, order.Count, i => Compare(sorted[i - 1], sorted[i]) < 0, token);
                        var sorted = order.ToArray();
                        if (!Ordered(sorted))
                        {
                            ParallelSort.Sort(sorted, Compare);
                            if (Ordered(sorted))
                                for (int n = 0; n < sorted.Length; n++) order[n] = sorted[n];
                            else order.Sort(Compare);
                        }
                    }
                    else if (order.Count > 1) order.Sort(Compare);
                    // They are handed over by their place in the read, not as paths. A path is put together for
                    // each only where it may be in the list already or an item given as itself, where the folder
                    // holds one name twice - and everywhere once anything was left out.
                    int picked = order.Count;
                    if (picked > 0 && (listed || single || skip.Count > 0 || ownIn.Contains(read.Path) || Twins(entriesHere)))
                    {
                        picked = 0;
                        for (int n = 0; n < order.Count; n++)
                        {
                            if ((n & 4095) == 0) token.ThrowIfCancellationRequested();
                            string path = at.PathOf(entriesHere[order[n]].Name);
                            if (listed && _already.Has(path)) existing++;
                            else if (skip.Contains(path) || rules.Block(path, entriesHere[order[n]].IsFolder) != null) skipped++;
                            else if (seen.Add(path)) order[picked++] = order[n];
                        }
                        order.RemoveRange(picked, order.Count - picked);
                    }
                    inside += picked;
                    bool whole = takeFiles && !single;
                    if (whole || picked > 0)
                        result.Parts.Add(new FolderPicks { Read = read, AllFiles = whole, Entries = picked > 0 ? order.ToArray() : null });
                }
                return inside;
            }

            if (!_rename)
            {
                var whole = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in entries)
                    if (entry.Nodes == null && entry.IsFolder && entry.Blocked == null && !entry.Listed) whole[entry.Path.TrimEnd('\\')] = entry;
                foreach (var entry in entries)
                {
                    token.ThrowIfCancellationRequested();
                    if (entry.Nodes != null) continue;
                    Entry above = null;
                    if (whole.Count > 0)
                        for (string parent = ParentOf(entry.Path); parent != null && above == null; parent = ParentOf(parent))
                            whole.TryGetValue(parent.TrimEnd('\\'), out above);
                    if (above != null) tally.Details[entry] = (string.Format(Words.Get("Included with {0}"), above.Name), false);
                    else if (entry.Blocked != null) tally.Details[entry] = (CopyStatus.Sentence(entry.Blocked), true);
                    else if (entry.Listed) tally.Details[entry] = (Words.Get("Already in list"), true);
                    else
                    {
                        tally.Known++;
                        bool known = entry.Scan.Tree != null && entry.Scan.Current;
                        if (known) tally.Bytes[entry] = entry.Scan.Tree.MetricOf(entry.Scan.Node);   // (as in the list beside it)
                        if (known && !entry.Typed)
                        {
                            var set = SetFor(entry.Scan, false);
                            set.Taken[entry.Scan.Node] = true;
                            set.Nodes.Add(entry.Scan.Node);
                        }
                        else if (known)
                        {
                            SetFor(entry.Scan, false).Taken[entry.Scan.Node] = true;   // (a search result that holds it does not give it again)
                            items.Add(entry.Path);
                            if (entry.IsFolder) folderPaths.Add(entry.Path);
                        }
                        else
                        {
                            items.Add(entry.Path);
                            if (entry.IsFolder) folderPaths.Add(entry.Path);
                            tally.SizesMissing = true;
                        }
                    }
                }
                // Search results come after the single items: one already taken, or below a folder that is taken
                // whole, is not taken twice.
                foreach (var entry in entries)
                {
                    if (entry.Nodes == null) continue;
                    var tree = entry.Scan.Tree;
                    var nodes = entry.Nodes;
                    var set = SetFor(entry.Scan, true);
                    var kept = _copy ? new bool[nodes.Length] : Kept(tree, nodes, token);
                    var take = new bool[nodes.Length];
                    var wholeFolders = new BitArray(tree.Count);
                    foreach (int node in set.Nodes)
                        if (tree.IsDir(node)) wholeFolders[node] = true;
                    foreach (var folder in whole.Values)
                        if (folder.Typed && folder.Scan.Tree == tree) wholeFolders[folder.Scan.Node] = true;
                    int added = 0, existing = 0, skipped = 0, cannot = 0;
                    long bytes = 0;
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        int node = nodes[i];
                        if (!tree.IsAlive(node) || set.Taken[node]) continue;
                        if (set.Skip.Contains(node)) skipped++;
                        else if (set.Listed != null && set.Listed[node]) existing++;
                        else if (kept[i]) cannot++;
                        else
                        {
                            take[i] = true;
                            if (tree.IsDir(node)) wholeFolders[node] = true;
                        }
                    }
                    for (int i = 0; i < nodes.Length; i++)
                    {
                        if (!take[i]) continue;
                        token.ThrowIfCancellationRequested();
                        int node = nodes[i];
                        bool covered = false;
                        for (int n = tree.Parent[node]; n >= 0 && !covered; n = n == tree.Root ? -1 : tree.Parent[n]) covered = wholeFolders[n];
                        if (covered) continue;
                        set.Taken[node] = true;
                        set.Nodes.Add(node);
                        bytes += tree.MetricOf(node);
                        added++;
                    }
                    tally.Known += added;
                    if (added > 0) tally.Bytes[entry] = bytes;
                    tally.Details[entry] = Batch(added, existing, skipped, cannot, Words.Get("{0} protected"));
                }
                result.Items = items.ToArray();
                result.Folders = folderPaths.ToArray();
                return tally;
            }

            var batches = new List<Entry>();
            foreach (var entry in entries)
            {
                token.ThrowIfCancellationRequested();
                if (entry.Nodes != null)
                {
                    batches.Add(entry);
                    continue;
                }
                var use = Use(entry);
                if (entry.IsFolder) result.Chosen.Add(new AddedFolder(entry.Path, entry.Adds));
                bool contents = entry.IsFolder && (use.Files || use.Dirs), wantSelf = !entry.IsFolder || use.Self;
                bool own = wantSelf && entry.Blocked == null && !entry.Listed;
                int inside = 0, existing = 0, skipped = 0, above = 0;
                bool scanned = entry.Scan.Tree != null && entry.Scan.Current;
                // An item ticked in the list is taken from the scan the list shows. A folder that was typed, pasted
                // or dropped is only known to a scan held for another location: what it holds is listed from the
                // disk, so it is what is there now, however old that scan. Only one too large to list in a moment
                // is counted from the scan first, and only what changed in it since is listed when it is added.
                bool large = scanned && entry.Borrowed && contents && use.Deep && !(entry.Disk is { Deep: true }) &&
                    (entry.Scan.Tree.Dirs[entry.Scan.Node] >= ScanCountFolders ||
                     entry.Scan.Tree.Files[entry.Scan.Node] + entry.Scan.Tree.Dirs[entry.Scan.Node] >= ScanCountEntries), fromScan = large && !exact;
                if (scanned && (!entry.Borrowed || !contents || fromScan))
                {
                    var set = SetFor(entry.Scan, contents);
                    int node = entry.Scan.Node;
                    if (own && !set.Taken[node])
                    {
                        set.Taken[node] = true;
                        set.Nodes.Add(node);
                        Itself(entry.Path);   // a folder read from the disk does not give it a second time
                    }
                    else if (own)
                    {
                        // An earlier folder already brought it in.
                        tally.Details[entry] = (Words.Get("Included with a folder above"), false);
                        if (!contents) continue;
                        own = false;
                    }
                    if (contents)
                    {
                        inside = Inside(set, entry.Scan.Tree, FolderItems(entry.Scan.Tree, node, entry.Scan.Version, use.Files, use.Dirs, use.Deep, token), use.Dirs, ref existing, ref skipped, ref above);
                        tally.FromScan |= fromScan;
                    }
                }
                else
                {
                    if (own)
                    {
                        Itself(entry.Path);
                        items.Add(entry.Path);
                    }
                    if (contents)
                    {
                        // Its contents are read after the loop, a folder before the folders inside it.
                        tally.Known += own ? 1 : 0;
                        result.UsesContents |= entry.Own == null && (rule & Within) != 0;
                        List<FolderRead> changed = null;
                        if (large && RenameList.ReadChanged(entry.Scan.Tree, entry.Scan.Node, _renameFileProtection, token, found) is var (same, read))
                        {
                            var tree = entry.Scan.Tree;
                            changed = read;
                            inside = Inside(SetFor(entry.Scan, true), tree, ItemsOf(tree, same, use.Files, use.Dirs, token), use.Dirs, ref existing, ref skipped, ref above);
                            // Another item that may hold some of it too, from the disk or another scan, does not give it again.
                            if (entries.Any(other => other != entry && (other.Nodes != null ? other.Scan.Tree != tree
                                    : other.IsFolder && (Safety.IsUnder(other.Path, entry.Path) || Safety.IsUnder(entry.Path, other.Path)))))
                                foreach (int at in same)
                                {
                                    string path = tree.GetPath(at);
                                    if (path.Length > 3) path = path.TrimEnd('\\');
                                    if (use.Files) filesFrom.Add(path);
                                    if (use.Dirs) foldersFrom.Add(path);
                                }
                        }
                        onDisk.Add((entry, wantSelf, own, use.Files, use.Dirs, use.Deep, changed, (inside, existing, skipped, above)));
                        continue;
                    }
                }
                tally.Known += (own ? 1 : 0) + inside;
                result.UsesContents |= contents && entry.Own == null && (rule & Within) != 0;
                if (entry.IsFolder) tally.Counts[entry] = (own ? 1 : 0) + inside;
                var line = Describe(entry, wantSelf, own, contents, inside, existing, skipped, above);
                if (fromScan && line.Detail == null) line.Detail = string.Format(Words.Get("Scanned {0}"), Words.Age(entry.Scan.Tree.ScannedAt.ToUniversalTime().ToFileTimeUtc()));
                tally.Details[entry] = line;
            }
            // A folder is read before the folders inside it, so what both would give is counted with the one above.
            if (onDisk.Count > 1 && onDisk.Any(item => item.Deep))
                onDisk.Sort((a, b) => string.Compare(a.Entry.Path.TrimEnd('\\'), b.Entry.Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
            // No disk waits until another one is read.
            var disks = onDisk.Where(item => item.Changed == null).GroupBy(item => Core.Copy.PasteQueue.DiskOf(item.Entry.Path)).ToArray();
            if (disks.Length > 1)
                try
                {
                    Parallel.ForEach(disks, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = disks.Length }, disk =>
                    {
                        foreach (var item in disk) DiskReads(item.Entry, item.Deep, token);
                    });
                }
                catch (AggregateException) { token.ThrowIfCancellationRequested(); }   // (asked for again below, it says why)
            foreach (var (entry, wantSelf, own, files, dirs, deep, changed, same) in onDisk)
            {
                var (inside, existing, skipped, above) = same;
                inside += InsideDisk(entry, changed, files, dirs, deep, ref existing, ref skipped, ref above);
                tally.Known += inside;
                tally.Counts[entry] = (own ? 1 : 0) + inside;
                tally.Details[entry] = Describe(entry, wantSelf, own, true, inside, existing, skipped, above);
            }
            // Search results come last. Each match is added as a ticked row would be, and each folder among them
            // gives what the rule says. What a folder read from the disk gave already is not taken a second time.
            bool given = filesFrom.Count > 0 || foldersFrom.Count > 0;
            foreach (var entry in batches)
            {
                token.ThrowIfCancellationRequested();
                var tree = entry.Scan.Tree;
                var set = SetFor(entry.Scan, true);
                var (self, files, dirs, deep) = Use(entry);
                bool expand = entry.HasFolders && (files || dirs);
                HashSet<int> blocked = null;
                if (entry.HasFolders && self)
                {
                    var folders = new List<int>();
                    foreach (int node in entry.Nodes)
                        if (tree.IsDir(node)) folders.Add(node);
                    blocked = BlockedFolders(tree, folders, token);
                }
                int added = 0, listed = 0, left = 0, cannot = 0, above = 0, lastParent = -2;
                bool filesGiven = false, foldersGiven = false;
                foreach (int node in entry.Nodes)
                {
                    if (!tree.IsAlive(node)) continue;
                    if (set.Skip.Contains(node)) { left++; continue; }
                    bool dir = tree.IsDir(node);
                    if (given && tree.Parent[node] != lastParent)
                    {
                        lastParent = tree.Parent[node];
                        string at = lastParent < 0 || tree.Has(lastParent, NodeFlags.Virtual) ? null : tree.GetPath(lastParent);
                        if (at != null && at.Length > 3) at = at.TrimEnd('\\');
                        filesGiven = at != null && filesFrom.Contains(at);
                        foldersGiven = at != null && foldersFrom.Contains(at);
                    }
                    if (dir ? foldersGiven : filesGiven) above++;
                    else if (!dir || self)
                    {
                        if (set.Listed != null && set.Listed[node]) listed++;
                        else if (blocked != null && blocked.Contains(node)) cannot++;
                        else if (!set.Taken[node])
                        {
                            set.Taken[node] = true;
                            set.Nodes.Add(node);
                            added++;
                        }
                    }
                    if (dir && expand) added += Inside(set, tree, FolderItems(tree, node, entry.Scan.Version, files, dirs, deep, token), dirs, ref listed, ref left, ref above);
                }
                tally.Known += added;
                if (expand) result.UsesContents = true;
                tally.Details[entry] = Batch(added, listed, left, cannot, Words.Get("{0} can’t be renamed"));
            }
            result.Items = items.ToArray();
            // What the page remembers for next time is the choice for all, not one folder's own.
            result.Deep = rule.HasFlag(FolderUse.Deep) && (rule & (FolderUse.Files | FolderUse.Folders)) != 0;
            return tally;
        }

        /// <summary>It has subfolders, which "Include subfolders" would look into.</summary>
        static bool GoesDeeper(Entry entry)
        {
            if (entry.Scan.Tree is FileTree tree) return tree.Dirs[entry.Scan.Node] > 0;
            try { return Directory.EnumerateDirectories(entry.Path).Any(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        // The note under a Rename item, in full width: only where there is something to know beyond what it adds and how many,
        // and in the color of a warning only where it adds nothing though something was asked for.
        static (string Detail, bool Warn) Describe(Entry entry, bool wantSelf, bool own, bool contents, int inside, int existing, int skipped, int above)
        {
            if (!entry.IsFolder) return (entry.Listed ? Words.Get("Already in list") : null, false);
            var notes = new List<string>();
            if (wantSelf && !own) notes.Add(entry.Listed ? Words.Get("The folder itself is already in the list.") : Words.Get("This folder can’t be renamed") + ".");
            if (contents && inside == 0 && above > 0 && existing == 0 && skipped == 0)
                // Another item to add gave everything this folder would: nothing is wrong, and nothing comes twice.
                notes.Add(Words.Get("Everything inside is already in the items to add."));
            else if (contents && inside == 0) notes.Add(Words.Get(existing > 0 && skipped == 0 ? "Everything inside is already in the list." : entry.Adds.HasFlag(FolderUse.Deep) || !GoesDeeper(entry) ? "Nothing inside to add."
                : "Nothing to add directly in this folder. Check “Include subfolders” to add items from deeper folders."));
            else if (existing > 0 || skipped > 0)
                notes.Add(string.Join(", ", new[] { existing > 0 ? string.Format(Words.Get("{0} already in list"), existing.ToString("N0")) : null,
                    skipped > 0 ? string.Format(Words.Get("{0} skipped"), skipped.ToString("N0")) : null }.Where(part => part != null)));
            if (!contents && !wantSelf) notes.Add(Words.Get(entry.IsDrive ? "Nothing is chosen for this drive." : "Nothing is chosen for this folder."));
            else if (!contents && !own) notes.Add(Words.Get("Check Files inside or Folders inside to add what is in it."));
            bool nothing = !own && inside == 0 && above == 0 && existing == 0;
            return (notes.Count == 0 ? null : string.Join(" ", notes), nothing && !entry.Listed);
        }

        async void Recount()
        {
            _counting?.Cancel();
            if (_entries.Count == 0)
            {
                // Nothing to count, as when the dialog opens.
                _counting = null;
                StopReads(new Entry[0]);
                _tally = new Tally();
                UpdateAdd();
                return;
            }
            using var work = _counting = new CancellationTokenSource();
            var entries = _entries.ToArray();
            var rule = _rule;
            var excluded = _excluded.ToArray();
            StopReads(entries);
            if (_rename) SeekScans(entries);
            // Reading a folder's contents out of a scan can cover millions of entries: not on the window's thread.
            // So can listing a folder from the disk.
            bool heavy = entries.Any(entry => entry.Nodes != null) ||
                _rename && entries.Any(entry => entry.IsFolder && (entry.Adds & Within) != 0);
            UpdateAdd();
            DispatcherTimer watch = null;
            try
            {
                Tally tally;
                if (!heavy) tally = Count(entries, rule, excluded, work.Token);
                else
                {
                    long read = 0;
                    watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                    watch.Tick += (s, e) =>
                    {
                        long now = Interlocked.Read(ref read) + ReadOf(entries);
                        if (_counting == work && now > 0) Whole.Note = string.Format(Words.Get("Reading folders… {0} items so far"), now.ToString("N0"));
                    };
                    watch.Start();
                    using var loading = Loading.Begin(_window, Words.Get("Counting folder contents"), report: false, delayBar: true);
                    tally = await Task.Run(() => Count(entries, rule, excluded, work.Token, found => Interlocked.Add(ref read, found)), work.Token);
                }
                if (_closed || work.IsCancellationRequested) return;
                _tally = tally;
                ShowDetails(entries);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!_closed && !work.IsCancellationRequested) Problem(CopyStatus.Sentence(ex.Message)); }
            finally
            {
                watch?.Stop();
                if (_counting == work)
                {
                    _counting = null;
                    if (!_closed && _rename && FindAgain(unknown: false)) BasketChanged();   // (a scan changed while it was counted)
                    else UpdateAdd();
                }
            }
        }

        void ShowDetails(Entry[] entries)
        {
            foreach (var entry in entries)
            {
                _tally.Details.TryGetValue(entry, out var line);
                entry.Describe((line.Detail, line.Warn, _tally.Bytes.TryGetValue(entry, out long bytes) ? Format.Bytes(bytes) :
                    _tally.Counts.TryGetValue(entry, out int count) && count > 0 ? Counted(count, "item", "items") : null));
            }
        }

        void UpdateAdd()
        {
            int count = _tally.Known;
            bool counting = _counting != null;
            bool any = count > 0;
            Whole.Done.IsEnabled = any && !counting && !_busy;   // (a scan that runs may go on: what was picked already needs none)
            Whole.Done.Content = _busy ? Words.Get("Checking…") : counting ? Words.Get("Counting…") : !any ? Words.Get("Add items") : count == 1 ? Words.Get("Add 1 item") : string.Format(Words.Get("Add {0} items"), count.ToString("N0"));
            // a large folder was counted from a scan: Add lists it from the disk, so the number may differ a little
            string total = !any || counting ? "" : _tally.FromScan ? string.Format(Words.Get("About {0} items"), count.ToString("N0")) : Counted(count, "item", "items");
            long bytes = 0;
            foreach (long size in _tally.Bytes.Values) bytes += size;
            if (total.Length > 0 && bytes > 0)
                total += ", " + (_tally.SizesMissing ? string.Format(Words.Get("{0} and more"), Format.Bytes(bytes)) : Format.Bytes(bytes));
            Whole.ShowTotal(total);
            Whole.Note = counting ? Words.Get("Counting the items to add…") :
                _entries.Count > 0 && !any ? Words.Get("Nothing to add yet. Check the notes under the items to add.") :
                _rename ? Words.Get("Nothing changes until you rename in the preview.") : _ignore ? Words.Get("Ignoring a path never deletes it.") : _copy ? Words.Get("Nothing is copied or moved until you start it.") :
                    Words.Get("Nothing is deleted until you confirm in Delete.");
        }

        async void Accept()
        {
            if (_busy || _counting != null || _tally.Known == 0) return;
            // A scan that changed since an item was ticked no longer vouches for it. Show what holds now first. (Not for a folder
            // whose scan nobody picked: that is brought up to date from the disk below in any case.)
            bool stale = false, renewed = _rename && FindAgain(unknown: false);
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var entry = _entries[i];
                if (entry.Scan.Tree == null || entry.Scan.Current) continue;
                stale = true;
                if (entry.Nodes != null)
                {
                    _byPath.Remove(entry.Path);
                    _entries.RemoveAt(i);
                    continue;
                }
                var fresh = EntryFor(entry.Path, entry.IsFolder);
                fresh.Choose(entry.Own);
                _byPath[fresh.Path] = fresh;
                _entries[i] = fresh;
            }
            if (stale)
            {
                BasketChanged();
                Problem(Words.Get("A scan changed. Check the items to add, then choose Add again."));
                return;
            }
            var tally = _tally;
            // A single scanned name may already have changed, for instance after Undo.
            // A drive contributes its contents only. The root itself is never a rename target.
            var outside = _entries.Where(entry => entry.Scan.Tree == null || _rename && entry.Nodes == null && !entry.IsDrive).Select(entry => (entry.Path, entry.IsFolder)).ToArray();
            Busy(true);
            try
            {
                var token = _checking.Token;
                using var loading = Loading.Begin(_window, Words.Get("Checking items to add"), report: false, delayBar: true);
                if (outside.Length > 0)
                    await Task.Run(() =>
                    {
                        // Check again at Add, even if these paths were just pasted.
                        var adding = _rename && outside.Length == tally.Result.Items.Length && tally.Result.Known.Count == 0 &&
                            !Array.Exists(outside, item => item.IsFolder) ? tally.Result : null;
                        var paths = Array.ConvertAll(outside, item => item.Path);
                        var details = _copy && !_ignore && tally.Result.Scanned.Count == 0 && paths.Length >= 256 && paths.SequenceEqual(tally.Result.Items)
                            ? new (long Size, long Modified)[paths.Length] : null;
                        var checkedItems = CheckPaths(paths, token, dropped: false, adding, details).Found;
                        for (int i = 0; i < outside.Length; i++)
                        {
                            var (path, folder) = outside[i];
                            if (checkedItems[i].Path == null) throw new IOException(string.Format(Words.Get("Couldn't open {0}. Check the path and try again."), path));
                            if (checkedItems[i].Folder != folder) throw new IOException(Words.Get("An item changed. Select it again.") + " " + path);
                        }
                        tally.Result.Details = details;
                    }, token);
                if (_closed) return;
                if (tally.FromScan || renewed)
                {
                    // The count came from a scan. What joins the list is what the folders hold now: read here, once.
                    var entries = _entries.ToArray();
                    var rule = _rule;
                    var excluded = _excluded.ToArray();
                    long read = 0;
                    var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                    watch.Tick += (s, e) =>
                    {
                        long now = Interlocked.Read(ref read) + ReadOf(entries);
                        if (!_closed && now > 0) Whole.Note = string.Format(Words.Get("Reading folders… {0} items so far"), now.ToString("N0"));
                    };
                    watch.Start();
                    try { tally = await Task.Run(() => Count(entries, rule, excluded, token, found => Interlocked.Add(ref read, found), exact: true), token); }
                    finally { watch.Stop(); }
                    if (_closed) return;
                    _tally = tally;
                    ShowDetails(entries);
                    if (tally.Known == 0)
                    {
                        Problem(Words.Get("These folders hold nothing to add now."));
                        return;
                    }
                }
                Result = tally.Result;
                _window.DialogResult = true;
            }
            catch (Exception ex) { if (!_closed) Problem(CopyStatus.Sentence(ex.Message)); }
            finally { Busy(false); }
        }
    }
}
