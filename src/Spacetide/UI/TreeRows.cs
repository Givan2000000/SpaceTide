using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI
{
    /// <summary>One visible row of the flattened, virtualized folder tree.</summary>
    public sealed class TreeRow : INotifyPropertyChanged
    {
        public int Node { get; set; }
        public int Depth;
        /// <summary>The depth, for the share bar's colour (a binding needs a property).</summary>
        public int Level => Depth;
        /// <summary>What the item is, or what fills the folder.</summary>
        public FileCategory Kind => _tree == null || Waiting ? FileCategory.Folder : _tree.IsDir(Node) ? FolderKinds.Of(_tree, Node) : FileTypes.Of(_tree, Node);
        /// <summary>When it last changed, as far as that is known.</summary>
        public long Changed => _tree == null || Waiting || IsDetail ? 0 : _tree.Modified[Node];
        /// <summary>The bar behind the row (RowBar): its length, the fainter one of the share of the folder, and the colour.</summary>
        public double BarShare => Settings.Current.CompareBars == BarComparison.Parent ? Fraction : TotalFraction;
        public double BarWithin => Settings.Current.CompareBars == BarComparison.Both ? Fraction : 0;
        public Brush BarInk => !ShareBars.BehindRows ? null : IsDetail ? ShareBars.Row(Depth, FileCategory.Folder) : InChart is uint color ? ShareBars.RowIn(color) : ShareBars.Row(Depth, Kind, Changed);
        /// <summary>The same for the bar in a column of its own; null for the color that goes with its kind.</summary>
        public Brush BarFill => InChart is uint color ? ShareBars.FillIn(color) : null;
        /// <summary>The colors the items have on the chart beside the list.</summary>
        internal Func<int, uint?> Colors;
        uint? InChart => _inked = Colors == null || IsDetail || Waiting || ShareBars.Coloring != BarColoring.Kinds ? null : Colors(Node);
        uint? _inked;   // (as it was last shown)
        internal void Recolor(Func<int, uint?> colors)
        {
            uint? was = _inked;
            Colors = colors;
            if (InChart != was) RefreshKind();
            else Raise(nameof(Icon));   // icons follow the chart even when bars use another palette
        }
        /// <summary>What fills the folders is known now, or shown differently.</summary>
        internal void RefreshKind()
        {
            Raise(nameof(Icon));
            Raise(nameof(BarInk));
            Raise(nameof(BarFill));
            Raise(nameof(Kind));
        }
        internal int Position, ExpandedChildren;
        bool _expanded;

        public bool IsExpanded
        {
            get => _expanded;
            set { _expanded = value; Raise(nameof(IsExpanded)); Raise(nameof(ChevronAngle)); }
        }

        public bool HasChildren { get; private set; }
        internal void HideChevron() { HasChildren = false; Raise(nameof(ChevronVisibility)); }
        public bool CanOpen { get; private set; }
        public string Name { get; private set; } = "";
        internal void RefreshWeight() => Raise(nameof(NameWeight));
        public FontWeight NameWeight => CanOpen && !Waiting ? Settings.Current.FolderWeight(TotalFraction) : FontWeights.Normal;
        public Controls.ItemSymbol Icon => _symbol ?? Controls.ItemSymbol.In(Colors, Node, Controls.ItemSymbol.For(_tree, Node, Name));
        Controls.ItemSymbol _symbol;
        internal bool IsDetail => Node < 0;
        internal string Path => _tree.GetPath(Node);
        internal int ShortcutTarget { get; private set; } = -1;
        public Thickness Indent => new Thickness(Depth * 16, 0, 0, 0);
        public double ChevronAngle => _expanded ? 90 : 0;
        // Reserve the same indentation and arrow space for folders with no children.
        public Visibility ChevronVisibility => HasChildren ? Visibility.Visible : Visibility.Hidden;
        public string SizeText { get; private set; } = "";
        public string PercentText { get; private set; } = "";
        public string TotalPercent => SizeText == "" || ShortcutTarget >= 0 ? "" : SizeText == Format.Unknown ? Format.Unknown : Format.Percent(TotalFraction, 2);
        public string PercentTip => SizeText == "" || SizeText == Format.Unknown || ShortcutTarget >= 0 ? null :
            Depth == 0 ? string.Format(Words.Get("{0} of this location"), TotalPercent)
                : string.Format(Words.Get("{0} of parent, {1} of this location"), Format.Percent(Fraction, 2), TotalPercent);
        public double Fraction { get; private set; }
        public double TotalFraction { get; private set; }
        public string FilesText { get; private set; } = "";
        public string ModifiedText { get; private set; } = "";
        public string RecentText { get; private set; } = "";
        public string AppName { get; private set; } = "";

        // The columns a user may add are worked out when a cell of theirs asks (a column left out asks nothing).
        FileTree _tree;
        Core.Programs.InstalledApp _app;
        bool Waiting => SizeText == Format.Unknown;
        public string DiskText => Waiting ? Format.Unknown : IsDetail && CanOpen ? "" : Format.Bytes(_diskBytes);
        long _diskBytes;
        public string LogicalText => _tree == null ? "" : Waiting ? Format.Unknown : Format.Bytes(_tree.Size[Node]);
        public string FoldersText => _tree != null && _tree.IsDir(Node) ? _tree.Dirs[Node].ToString("N0") : "";
        public string TypeText => _tree == null || _tree.IsDir(Node) ? "" : KindText(FileTypes.Of(_tree, Node));
        /// <summary>A kind of file as the Type column shows it ("Archives & disk images", "Data"), in the chosen language.</summary>
        internal static string KindText(FileCategory kind) => Words.Get(FileTypes.Name(kind).Split(',')[0]);
        public string AppTip
        {
            get
            {
                if (_app == null) return null;
                var bits = new List<string> { string.Format(Words.Get("Installed app: {0}"), _app.Name) };
                if (_app.Publisher.Length > 0) bits.Add(_app.Publisher);
                if (_app.Launcher.Length > 0) bits.Add(string.Format(Words.Get("installed with {0}"), _app.Launcher));
                if (_app.Version.Length > 0) bits.Add("v" + _app.Version);
                if (_app.InstallDate.HasValue) bits.Add(string.Format(Words.Get("installed {0}"), Format.Day(_app.InstallDate.Value)));
                if (_app.MatchedBy == "folder name") bits.Add(Words.Get("matched by folder name"));
                return string.Join(", ", bits);
            }
        }
        public string ScanStatus { get; private set; }

        /// <summary>A location's scan as the row shows it: Ready once the tree shown holds its results, so that its sizes
        /// say so too (a location that finished since the tree was made is still scanning there, for a moment).</summary>
        internal static string Shown(Core.Scanning.LiveScan.Part part, FileTree t)
        {
            string status = part?.Status;
            return status == "Ready" && !Holds(t, part) ? "Scanning" : status;
        }

        static bool Holds(FileTree t, Core.Scanning.LiveScan.Part part) => t.ReadyParts?.Contains(part.Path) ?? part.Ready != null;
        internal void UpdateScanStatus(string status)
        {
            if (ScanStatus == status) return;
            ScanStatus = status;
            Raise(nameof(ScanStatus));
            Raise(nameof(AccessibleName));
        }
        public string AccessibleName => ScanStatus == null ? Name : Name + ", " + Words.Get(ScanStatus);
        public override string ToString() => AccessibleName;
        public Visibility AppVisibility => AppName.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        public string NameInk { get => _ink ?? Controls.FolderLines.Ink(Depth) ?? "Text"; private set => _ink = value; }
        string _ink;
        public string Tip { get; private set; }
        bool _tagged;
        string _tag, _tagTip;
        /// <summary>A word after the name for what the user has to know before anything else: that it belongs to Windows, or that
        /// it could not be read.  Its tip says what follows from it.</summary>
        public string Tag
        {
            get
            {
                if (_tagged || _tree == null || Node < 0 || IsDetail) return _tag;
                _tagged = true;
                if (_tree.Has(Node, NodeFlags.Denied))
                    (_tag, _tagTip) = (Words.Get(Elevation.IsAdministrator ? "No access" : "Needs administrator"), Unread);
                else if (Node != _tree.Root && !_tree.Has(Node, NodeFlags.Virtual) && Safety.IsSystem(_tree.GetPath(Node)))
                    (_tag, _tagTip) = (Words.Get("System"), Words.Get("Part of Windows. SpaceTide does not delete or rename it."));
                return _tag;
            }
        }
        public string TagTip => Tag == null ? null : _tagTip;
        static string Unread => Words.Get(Elevation.IsAdministrator ? "Windows did not let SpaceTide read this folder. Its size may be incomplete."
            : "Could not be read without administrator rights. The size may be incomplete.");

        // the theme's shared brushes, which change colour with it: rows made before a theme switch follow it

        public void Refresh(FileTree t, int scope = -1) => Refresh(t, scope, null);

        internal void Refresh(FileTree t, int scope, TreeDetails details)
        {
            if (IsDetail)
            {
                RefreshDetail(t, scope, details);
                Raise("");
                return;
            }
            ScanStatus = null;
            _tagged = false;
            _tag = _tagTip = null;
            int id = Node;
            bool dir = t.IsDir(id);
            CanOpen = dir;
            var f = t.Flags[id];
            Name = id != t.Root ? t.ShownName(id) : t.IsSet ? Controls.LocationButton.Label(t.Target) : Views.ExploreView.ShortName(t.RootPath);
            bool waiting = false;
            if (t.LiveSession != null && (t.IsSet ? t.Parent[id] == t.Root : id == t.Root))
            {
                var part = t.LiveSession.For(t.IsSet ? t.GetName(id) : t.RootPath);
                if (part != null)
                {
                    ScanStatus = Shown(part, t);
                    waiting = !Holds(t, part) && part.Previous == null && t.ChildCount[id] == 0;
                }
            }
            HasChildren = dir && (t.ChildCount[id] > 0 || details?.HasDetails(id) == true);
            if (dir && !HasChildren && t.LiveSession != null && !t.Has(id, NodeFlags.Junction | NodeFlags.Denied) && !(id == t.Root && t.IsSet))
            {
                string path = t.GetPath(id);
                var part = t.LiveSession.For(path);
                HasChildren = part != null && !part.Unavailable && part.Ready == null && !part.Listings.Complete.Contains(path);
            }
            long m = details?.Bytes(id) ?? t.MetricOf(id);
            _diskBytes = t.Metric == SizeMetric.OnDisk ? m : t.Alloc[id];
            int parent = Depth == 0 ? -1 : t.Parent[id];
            var measure = Settings.Current.ExploreMeasure;
            long files = dir ? t.Files[id] : 1;
            long total = parent < 0 ? 0 : measure == TreeMeasure.Files ? t.Files[parent] : details?.Bytes(parent) ?? t.MetricOf(parent);
            double frac = parent < 0 ? 1 : total == 0 ? 0 : (measure == TreeMeasure.Files ? files : m) / (double)total;
            PercentText = waiting ? Format.Unknown : parent >= 0 ? Format.Percent(frac, 2) : "";
            Fraction = Math.Max(0, Math.Min(1, frac));
            int root = scope >= 0 ? scope : t.Root;
            long scopeTotal = measure == TreeMeasure.Files ? t.Files[root] : details?.Bytes(root) ?? t.MetricOf(root);
            TotalFraction = id == root ? 1 : scopeTotal > 0 ? Math.Min(1, (measure == TreeMeasure.Files ? files : m) / (double)scopeTotal) : 0;
            SizeText = waiting ? Format.Unknown : measure == TreeMeasure.Files ? Format.Count(files) :
                measure == TreeMeasure.Percentage ? Format.Percent(frac) : measure == TreeMeasure.Share ? Format.Percent(TotalFraction) : Format.Bytes(m);
            FilesText = dir ? t.Files[id].ToString("N0") : "";
            ModifiedText = Settings.Current.LastChange(t.Modified[id]);
            RecentText = t.Recent[id] > 0 ? Format.Bytes(t.Recent[id]) : "";
            _tree = t;
            _app = AppState.I.Apps.ForNode(id);
            AppName = _app != null ? _app.Name : "";
            NameInk = (f & (NodeFlags.Metadata | NodeFlags.LinkDuplicate | NodeFlags.Junction)) != 0 ? "Text2" : null;
            _symbol = Settings.Current.TreeHardLinks && (f & (NodeFlags.HardLink | NodeFlags.LinkDuplicate)) != 0
                ? (f & NodeFlags.LinkDuplicate) != 0 ? Controls.ItemSymbol.SharedName : Controls.ItemSymbol.HardLink : null;

            // what the item details said of it, now on the name: a line for each thing worth knowing
            string tip = id == t.Root ? t.IsSet || Name == t.RootPath ? null : t.RootPath : t.IsSet && Name != t.GetName(id) ? t.GetName(id) : null;
            void Note(string line) => tip = tip == null ? line : tip + Environment.NewLine + line;
            if ((f & NodeFlags.Metadata) != 0) Note(Words.Get("Windows keeps its own records of this drive here."));
            else if ((f & NodeFlags.Junction) != 0) Note(Words.Get("A link to another folder or file. Its space is counted there, not here."));
            else if ((f & NodeFlags.Denied) != 0) Note(Unread);
            else if ((f & NodeFlags.LinkDuplicate) != 0) Note(Words.Get("This file has more than one name (hard links). Its space is counted once, at another of its names."));
            else if ((f & NodeFlags.Offline) != 0) Note(Words.Get("Cloud file, not stored on this PC."));
            else if ((f & NodeFlags.HardLink) != 0) Note(Words.Get("This file has more than one name (hard links). Its space is counted once, here."));
            if (dir && t.Size[id] > t.Alloc[id] * 2 && t.Size[id] - t.Alloc[id] > (1L << 30))
                Note(Words.Get("Cloud-only or compressed files here use much less space on disk than their size."));
            string drive = DriveNote(t, id);
            if (drive != null) Note(drive);
            if (_diskBytes != t.Alloc[id])
                Note(string.Format(Words.Get("This is {0} of scanned files plus the free or unaccounted space turned on under Filters."), Format.Bytes(t.Alloc[id])));
            var apps = AppState.I.Apps;
            var owner = _app == null && apps.AttachedTo(t) ? apps.Containing(id) : null;
            if (owner != null) Note(string.Format(Words.Get("Part of the installed app {0}."), owner.Name));
            Tip = tip;
            Raise("");
        }

        void RefreshDetail(FileTree t, int scope, TreeDetails details)
        {
            var entry = details.Get(Node);
            if (entry == null)
            {
                int source = ShortcutTarget = ~Node;
                bool shared = t.Has(source, NodeFlags.LinkDuplicate);
                Name = t.GetName(source) + "   (" + t.GetPath(t.Parent[source]) + ")";
                NameInk = shared ? "Text2" : null;
                _symbol = shared ? Controls.ItemSymbol.SharedName : Controls.ItemSymbol.HardLink;
                _diskBytes = t.Alloc[source];
                SizeText = Settings.Current.ExploreMeasure != TreeMeasure.Bytes ? "" : shared ? Words.Get("Shared") : Format.Bytes(t.MetricOf(source));
                Tip = t.GetPath(source) + Environment.NewLine + Words.Get(shared ? "Space counted at another name." : "Space counted here.") +
                    " " + Words.Get("Double-click to show this name in its folder.");
                return;
            }
            Name = entry.Name;
            if (entry.Type == TreeDetails.Kind.Links)
            {
                CanOpen = HasChildren = true;
                NameInk = null;
                _symbol = Controls.ItemSymbol.HardLink;
                int names = details.LinkNames(Node).Length;
                FilesText = Format.Count(names);
                Tip = string.Format(Words.Get(names == 1 ? "{0} name for hard-linked files." : "{0} names for hard-linked files."), FilesText) + " " +
                    Words.Get("The folders already include their space. Expand to browse the paths.");
                return;
            }
            bool free = entry.Type == TreeDetails.Kind.Free;
            NameInk = free ? "Success" : "Warning";
            _symbol = free ? Controls.ItemSymbol.FreeSpace : Controls.ItemSymbol.Unaccounted;
            _diskBytes = entry.Bytes;
            Fraction = entry.Bytes / (double)details.Bytes(entry.Parent);
            TotalFraction = entry.Bytes / (double)details.Bytes(scope);
            PercentText = Format.Percent(Fraction, 2);
            SizeText = Settings.Current.ExploreMeasure == TreeMeasure.Percentage ? Format.Percent(Fraction) :
                Settings.Current.ExploreMeasure == TreeMeasure.Share ? Format.Percent(TotalFraction) : Format.Bytes(entry.Bytes);
            Tip = free ? Words.Get("Space available on this drive at scan time.") :
                Words.Get("Space Windows uses outside your files, such as restore points.");
        }

        /// <summary>For a drive, or the scanned folder: its share of the drive, the drive's free space, and the space in
        /// use that no scanned file accounts for (restore points, other users' files, the file system's reserve).</summary>
        static string DriveNote(FileTree t, int id)
        {
            var capacity = t.Capacity(id);
            long total = capacity.Total > 0 ? capacity.Total : id == t.Root && !t.IsSet ? t.VolumeTotalBytes : 0;
            if (total <= 0) return null;
            string note = string.Format(Words.Get("{0} of the drive."), Format.Percent(t.Alloc[id] / (double)total));
            if (capacity.Total <= 0) return note;
            long unknown = capacity.Total - capacity.Free - t.Alloc[id];
            note += " " + string.Format(Words.Get("{0} free."), Format.Bytes(capacity.Free));
            if (t.LiveSession != null)
            {
                if (unknown > 0) note += " " + string.Format(Words.Get("{0} of the used space is still being accounted for."), Format.Bytes(unknown));
            }
            else if (unknown > (256L << 20))
                note += " " + string.Format(Words.Get("{0} is in use outside the scanned files: restore points, other users' files or the file system's reserve."), Format.Bytes(unknown));
            return note;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>Maintains the flattened list of rows for expand / collapse.</summary>
    public sealed class TreeRowList
    {
        internal TreeRowCollection Rows { get; }
        public TreeRowList() { Rows = new TreeRowCollection(MakeRow); }
        internal bool Bulk { get; private set; }
        int _revision;
        int? _pendingDepth;
        internal int? LiveDepth { get; private set; }
        readonly Dictionary<string, bool> _liveFolds = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        internal void CancelDepth() { _revision++; _pendingDepth = null; }
        FileTree _t;
        internal FileTree Tree => _t;
        TreeDetails _details;
        internal bool HasDetails => _details != null;
        internal TreeDetails SortDetails { get; private set; }
        /// <summary>What the shares of this location are of, as its row says it.</summary>
        internal long Whole(FileTree t, int root) => (t == _t ? _details : null)?.Bytes(root) ?? t.MetricOf(root);
        int _version;
        /// <summary>The colors the rows have from the chart beside them; null for those of their kinds.</summary>
        internal Func<int, uint?> Colors;
        internal int Root { get; private set; } = -1;
        readonly Dictionary<int, TreeRow> _locationRows = new Dictionary<int, TreeRow>();

        internal void UpdateScanStates()
        {
            var scan = _t?.LiveSession;
            if (scan == null) return;
            foreach (var row in _locationRows.Values)
                row.UpdateScanStatus(TreeRow.Shown(scan.For(_t.IsSet ? _t.GetName(row.Node) : _t.RootPath), _t));
        }

        /// <summary>
        /// Puts a folder's children in the order the user chose by clicking a column header (sorting the array in
        /// place); null keeps the scan's own order, largest first.  Each folder is sorted once, when it is opened.
        /// </summary>
        public Action<FileTree, int[]> Order
        {
            get => _order;
            set
            {
                if (_order == value) return;
                _order = value;
                _sorted.Clear();   // (put in another order)
            }
        }
        Action<FileTree, int[]> _order;
        readonly Dictionary<int, (int SourceCount, int[] Children)> _sorted = new Dictionary<int, (int, int[])>();

        /// <summary>The scan's own order (null), or the sorted or filtered copy for this folder.</summary>
        int[] SortedCopy(int parent, TreeDetails details, bool cache)
        {
            if (parent < 0)
            {
                if (cache && _sorted.TryGetValue(parent, out var group)) return group.Children;
                var names = (int[])details.LinkNames(parent).Clone();
                if (Order != null) Order(_t, names);
                else ParallelSort.Sort(names, (a, b) => _t.MetricOf(b).CompareTo(_t.MetricOf(a)));
                for (int i = 0; i < names.Length; i++) names[i] = ~names[i];
                if (cache) _sorted[parent] = (names.Length, names);
                return names;
            }
            bool extra = details?.NeedsOrder(parent) == true;
            if (Order == null && !Settings.Current.HideEmptyFolders && !extra) return null;
            int count = _t.ChildCount[parent];
            if (cache && _sorted.TryGetValue(parent, out var sorted) && sorted.SourceCount == count) return sorted.Children;
            var a = new int[count];
            _t.ChildList.CopyTo(_t.ChildStart[parent], a, 0, a.Length);
            if (Settings.Current.HideEmptyFolders) a = Array.FindAll(a, Visible);
            if (extra) a = details.Include(parent, a, Order == null);
            if (extra && Order != null)
            {
                SortDetails = details;
                try { Order(_t, a); }
                finally { SortDetails = null; }
            }
            else Order?.Invoke(_t, a);
            if (cache) _sorted[parent] = (count, a);
            return a;
        }

        // A directory with no entries is empty. An unreadable, linked or still-scanning directory has unknown contents.
        bool Visible(int id) => !IsKnownEmpty(_t, id);

        internal static bool IsKnownEmpty(FileTree tree, int id) => tree.IsDir(id) && tree.ChildCount[id] == 0 && tree.LiveSession == null &&
            !tree.Has(id, NodeFlags.Denied | NodeFlags.Junction | NodeFlags.Offline) && !(tree.IsSet && tree.Parent[id] == tree.Root);

        // Drawing a collapsed folder only needs to know whether one child can be shown. Sorting belongs to Expand.
        void UpdateChevron(TreeRow row)
        {
            if (!row.HasChildren || row.IsDetail || !Settings.Current.HideEmptyFolders || _details?.HasDetails(row.Node) == true || _t.ChildCount[row.Node] == 0) return;
            int start = _t.ChildStart[row.Node], end = start + _t.ChildCount[row.Node];
            for (int i = start; i < end; i++)
                if (Visible(_t.ChildList[i])) return;
            row.HideChevron();
        }

        public void Reset(FileTree t, int rootNode = -1)
        {
            // Live snapshots renumber nodes. Keep a chosen depth and the few folds changed by hand by path.
            bool sameScope = _t?.LiveSession != null && t != null && _t != t &&
                (t.LiveSession == _t.LiveSession || (t.LiveSession == null && t.Target == _t.Target)) &&
                Root >= 0 && rootNode >= 0 && string.Equals(_t.GetPath(Root), t.GetPath(rootNode), StringComparison.OrdinalIgnoreCase);
            if (!sameScope || _pendingDepth.HasValue) _liveFolds.Clear();
            LiveDepth = sameScope ? _pendingDepth ?? LiveDepth : null;
            CancelDepth();
            var expanded = new List<string>();
            if (!Bulk && _t?.LiveSession != null && t != null && t != _t && (t.LiveSession == _t.LiveSession || t.Target == _t.Target))
                foreach (var row in Rows.Realized)
                {
                    if (!row.IsExpanded) continue;
                    if (!row.IsDetail && row.Node != Root) expanded.Add(_t.GetPath(row.Node));
                }
            var folds = expanded.Count == 0 && t != null && t != _t ? FoldsFor(t, rootNode) : null;
            Bulk = false;
            bool keepRootFolded = _t?.LiveSession != null && t?.Target == _t.Target && Rows.Count > 0 &&
                Root >= 0 && _t.ChildCount[Root] > 0 && !Rows[0].IsExpanded && rootNode >= 0 &&
                string.Equals(_t.GetPath(Root), t.GetPath(rootNode), StringComparison.OrdinalIgnoreCase);
            _locationRows.Clear();
            _otherFolds = null;
            if (_t != t) Kinds = 0;
            _t = t;
            _details = TreeDetails.Create(t, _details);
            _version = t?.Version ?? -1;
            Root = rootNode >= 0 ? rootNode : t?.Root ?? -1;
            _sorted.Clear();
            Rows.Clear();
            if (t == null) return;
            var root = MakeRow(Root, 0);
            Rows.Add(root);
            if (folds != null)
            {
                if (folds.Contains(Root)) OpenAgain(root, folds);
                return;
            }
            if (!keepRootFolded) Expand(root);
            foreach (var saved in expanded)
            {
                int node = AppState.I.Find(t, saved);
                if (node >= 0 && Reveal(node) is TreeRow row) Expand(row);
            }
        }

        /// <summary>The folders open now, in a newer scan of the same location: a refresh closes none.  Null where that says nothing:
        /// another location, a scan still running, or so many open folders that finding each again would take long.</summary>
        HashSet<int> FoldsFor(FileTree newer, int rootNode)
        {
            const int most = 5000;
            if (_t == null || _t.LiveSession != null || newer.LiveSession != null || newer.Target != _t.Target || Root < 0 || rootNode < 0 || Rows.Count == 0 ||
                !string.Equals(_t.GetPath(Root), newer.GetPath(rootNode), StringComparison.OrdinalIgnoreCase)) return null;
            var folds = new HashSet<int>();
            foreach (var entry in Rows.Entries)
            {
                if (entry.Node < 0 || !Rows.IsExpanded(entry)) continue;
                if (folds.Count == most) return null;
                int now = entry.Node == Root ? rootNode : AppState.I.Find(newer, _t.GetPath(entry.Node));
                if (now >= 0) folds.Add(now);
            }
            return folds;
        }

        HashSet<int> _otherFolds;   // the folders open in this scan, also in the parts not listed now
        int _otherFoldsVersion;

        /// <summary>
        /// Lists another location in the same scan.  What was open stays
        /// open: in the part listed now, and in the part left, for when it is listed again.  A drive listed alone is always
        /// open: back among the others it is as it was before.
        /// </summary>
        internal void Reroot(int rootNode)
        {
            if (_t == null) return;
            bool current = _version == _t.Version;
            var folds = _otherFolds != null && _otherFoldsVersion == _t.Version ? _otherFolds : new HashSet<int>();
            foreach (var entry in Rows.Entries)
                if (entry.Node == Root) continue;
                else if (Rows.IsExpanded(entry)) folds.Add(entry.Node);
                else if (folds.Count > 0 && (entry.Node < 0 || _t.IsDir(entry.Node))) folds.Remove(entry.Node);
            // the folders already put in order (a sorted column, empty folders hidden) need not be sorted again
            var sorted = current ? new List<KeyValuePair<int, (int, int[])>>(_sorted) : null;
            Reset(_t, rootNode);
            if (sorted != null) foreach (var pair in sorted) _sorted[pair.Key] = pair.Value;
            _otherFolds = folds;
            _otherFoldsVersion = _t.Version;
            OpenAgain(Rows[0], folds);
        }

        TreeRow MakeRow(int node, int depth)
        {
            var r = new TreeRow { Node = node, Depth = depth, Colors = Colors };
            r.Refresh(_t, Root, _details);
            if (r.ScanStatus != null)
                _locationRows[node] = r;
            UpdateChevron(r);
            return r;
        }

        public void Toggle(TreeRow row)
        {
            CancelDepth();
            if (row.IsExpanded) Collapse(row);
            else Expand(row);
            if (LiveDepth.HasValue && _t.LiveSession != null)
                _liveFolds[_t.GetPath(row.Node)] = row.IsExpanded;
        }

        public void Expand(TreeRow row)
        {
            if (_t == null || row.IsExpanded || !row.HasChildren) return;
            var sorted = SortedCopy(row.Node, _details, cache: true);
            int count = sorted?.Length ?? _t.ChildCount[row.Node];
            if (count == 0)
            {
                if (row.IsDetail) row.HideChevron();
                return;
            }
            row.ExpandedChildren = count;
            row.IsExpanded = true;
            int at = Rows.IndexOf(row) + 1, depth = row.Depth + 1;
            if (sorted != null) Rows.InsertChildren(at, sorted, 0, count, depth);
            else Rows.InsertChildren(at, _t.ChildList, _t.ChildStart[row.Node], count, depth);
            if (row.Node >= 0) NoteKinds(row.Node);
        }

        /// <summary>The kinds of the files in the folders opened so far, a bit for each <see cref="FileCategory"/>: the Type
        /// column has room for their names.</summary>
        internal int Kinds { get; private set; }
        internal Action NewKind;

        void NoteKinds(int folder)
        {
            // the largest are in front, and of a very long folder they are enough
            int start = _t.ChildStart[folder], end = start + Math.Min(_t.ChildCount[folder], 4096), kinds = Kinds;
            for (int i = start; i < end; i++) kinds |= 1 << (int)FileTypes.Of(_t, _t.ChildList[i]);
            if (kinds == Kinds) return;
            Kinds = kinds;
            NewKind?.Invoke();
        }

        public void Collapse(TreeRow row)
        {
            if (!row.IsExpanded) return;
            row.IsExpanded = false;
            int i = Rows.IndexOf(row) + 1;
            Rows.RemoveChildren(i, row.Depth, row.ExpandedChildren);
        }

        public TreeRow Find(int node)
        {
            if (node < 0) return null;
            int i = Rows.IndexOfNode(node);
            return i >= 0 ? Rows[i] : null;
        }

        /// <summary>What finds the row again once the list may have been made anew, also from a later state of the scan, which counts its
        /// items anew; null where it is gone.</summary>
        internal Func<TreeRow> Follow(TreeRow row)
        {
            var (t, node) = (_t, row.Node);
            string path = node < 0 ? null : t.GetPath(node);
            return () => Rows.IndexOf(row) >= 0 && row.Node == node ? row
                : _t == t ? Rows.IndexOfNode(node) is var at && at >= 0 ? Rows[at] : null
                : path == null || _t == null ? null : Find(AppState.I.Find(_t, path));
        }

        /// <summary>Expands the ancestors of a node so its row exists; returns the row.</summary>
        public TreeRow Reveal(int node)
        {
            if (_t == null || node < 0 || (node != Root && Settings.Current.HideEmptyFolders && !Visible(node))) return null;
            var existing = Find(node);
            if (existing != null) return existing;
            var chain = new List<int>();
            for (int v = node; v >= 0; v = _t.Parent[v])
            {
                chain.Add(v);
                if (v == Root) break;
            }
            if (chain[chain.Count - 1] != Root) return null;
            chain.Reverse();
            TreeRow row = null;
            // each folder's row is looked for after its parent's, where its children follow it: one pass down the list,
            // not one from the top for each level
            for (int i = 0, at = 0; i < chain.Count; i++, at++)
            {
                at = Rows.IndexOfNode(chain[i], at);
                if (at < 0) return null;
                row = Rows[at];
                if (i < chain.Count - 1) Expand(row);
            }
            return row;
        }

        public void RefreshAll()
        {
            if (_t == null) return;
            if (_version != _t.Version) { Rebuild(); return; }
            foreach (var row in Rows.Realized)
            {
                row.Refresh(_t, Root, _details);
                UpdateChevron(row);
            }
        }

        /// <summary>Re-reads child order (after a metric switch) while keeping expansion state.</summary>
        public void Rebuild()
        {
            if (_t == null) return;
            _details = TreeDetails.Create(_t, _details);
            _version = _t.Version;
            var expanded = new HashSet<int>();
            foreach (var entry in Rows.Entries)
                if (Rows.IsExpanded(entry)) expanded.Add(entry.Node);
            _sorted.Clear();
            Rows.Clear();
            var root = MakeRow(Root, 0);
            Rows.Add(root);
            if (expanded.Contains(Root)) OpenAgain(root, expanded);
        }

        void OpenAgain(TreeRow root, HashSet<int> expanded)
        {
            // A restored expansion can be thousands of folders deep.
            var pending = new Stack<TreeRow>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var row = pending.Pop();
                Expand(row);
                int i = Rows.IndexOf(row) + 1;
                while (i < Rows.Count && Rows.DepthAt(i) == row.Depth + 1)
                {
                    if (expanded.Contains(Rows.NodeAt(i))) pending.Push(Rows[i]);
                    i++;
                }
            }
        }

        // A single compact index supports scrolling straight to the last entry, even when one folder has millions.
        // Build it in slices. The previous list stays usable until the complete replacement is ready.
        internal async Task<bool> SetDepth(int? levels, Action<int> progress, Action beforeReplace, bool restoreLive = false)
        {
            int request = ++_revision;
            if (_t == null) return false;
            int version = _t.Version;
            _pendingDepth = restoreLive ? null : levels;
            Dictionary<int, bool> folds = null;
            if (restoreLive && _liveFolds.Count > 0)
            {
                folds = new Dictionary<int, bool>();
                foreach (var pair in _liveFolds)
                {
                    int id = _t.FindByPath(pair.Key);
                    if (id >= 0) folds[id] = pair.Value;
                }
            }
            var expanded = new HashSet<int>();
            if (!levels.HasValue)
                foreach (var entry in Rows.Entries)
                    if (Rows.IsExpanded(entry)) expanded.Add(entry.Node);
            var result = new TreeRowCollection.Entry[4];
            int used = 0;
            // The old rows can still be realized while the replacement yields to input.
            var details = TreeDetails.Create(_t, _details);
            var parents = new Stack<(int Start, int Count, int Next, int[] Order)>();
            int node = Root;
            var slice = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                int depth = parents.Count;
                bool hasChildren = node < 0 ? details.IsGroup(node) : _t.ChildCount[node] > 0 || depth <= 1 && details?.HasDetails(node) == true;
                bool open = hasChildren && (folds != null && folds.TryGetValue(node, out bool manual)
                    ? manual : levels.HasValue ? depth < levels.Value : expanded.Contains(node));
                if (open)
                {
                    var order = SortedCopy(node, details, cache: false);
                    int count = order?.Length ?? _t.ChildCount[node];
                    if (count != 0) parents.Push((order == null ? _t.ChildStart[node] : 0, count, 0, order));
                    else open = false;
                }
                if (used == result.Length) Array.Resize(ref result, used * 2);
                result[used++] = new TreeRowCollection.Entry(node, depth, open);
                if ((used & 511) == 0 && (used == 8192 || slice.ElapsedMilliseconds >= 8))
                {
                    progress(used);
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    if (request != _revision || version != _t.Version) return false;
                    slice.Restart();
                }
                while (parents.Count > 0 && parents.Peek().Next == parents.Peek().Count) parents.Pop();
                if (parents.Count == 0) break;
                var parent = parents.Pop();
                node = parent.Order == null ? _t.ChildList[parent.Start + parent.Next] : parent.Order[parent.Next];
                parent.Next++;
                parents.Push(parent);
            }
            // WPF otherwise searches the entire new list for the old selection, creating every row.
            beforeReplace();
            _pendingDepth = null;
            if (_t.LiveSession == null || (levels.HasValue && !restoreLive)) _liveFolds.Clear();
            LiveDepth = _t.LiveSession == null ? null : levels ?? LiveDepth;
            Bulk = true;
            _version = version;
            _sorted.Clear();
            _details = details;
            Rows.Replace(result, used);
            return true;
        }

    }
}
