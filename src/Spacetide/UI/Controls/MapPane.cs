using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The map beside a page's list: where on the drive its files are.  They are in colour, everything else is dark; a click on
    /// one chooses it in the list, and what the list has chosen is marked here.
    /// </summary>
    public sealed partial class MapPane : DockPanel
    {
        readonly TreemapChart _map = new TreemapChart { ExploreMode = true, ExtensionsOverride = false, Mode = ColorMode.Type, Margin = new Thickness(8 - TreemapChart.Rim) };
        readonly TextBlock _title = new TextBlock { Style = V.StyleOf("PaneTitle") };
        readonly OneLine _tools = new OneLine();
        readonly MapZoom _zoom;
        readonly Button _close;
        readonly Picker _color = new Picker { Quiet = true, Caption = Words.Get("Color by"), ToolTip = Words.Get("Choose what the chart colors represent") };
        // while part of the map is pale: which files have a colour, the kinds with most of them, and the rest
        readonly MapKey _key = new MapKey();
        readonly KeyLights _chips = new KeyLights();
        readonly KindSums _sums = new KindSums();
        const int MostKinds = 3, Counted = 20000;
        FileCategory[] _kinds = Array.Empty<FileCategory>();
        long[] _litSums;
        FileTree _tree;
        int _root = -1, _chosen = -1;
        BitArray _lit;
        (int Version, SizeMetric Metric, int Format, string Look) _drawn;   // the scan and the settings the map was drawn with
        bool _anyLit, _seen = true;        // something is lit; some of it can be seen where the map is now

        public MapPane()
        {
            LastChildFill = true;
            Title = Words.Get("Where the files are");
            _color.SetResourceReference(TagProperty, "IcColor");
            OfferChange();
            Offer("File types", ColorMode.Type);
            Offer("Folders", ColorMode.Folder);
            Offer("Activity", ColorMode.Age);
            _zoom = new MapZoom(() =>
            {
                ShowFolder();
                ShowKey();
            });
            _close = V.Button(null, (s, e) => Closed?.Invoke(), "PaneClose");
            var head = new Border { Style = V.StyleOf("PaneHead"), Child = new DockPanel { Children = { _close, new OneLine { Children = { _title, _zoom.Head, _color, _tools } } } } };
            OneLine.SetDrop(_zoom.Head, 0);
            OneLine.SetDrop(_color, 2);
            OneLine.SetDrop(_tools, 1);
            SetDock(_close, Dock.Right);
            SetDock(head, Dock.Top);
            Children.Add(head);
            SetDock(Note, Dock.Top);
            Children.Add(Note);
            _key.ToolTip = _title.ToolTip = Words.Get("Each box is a file. The larger the box, the larger the file.");
            Loaded += (s, e) =>
            {
                FolderKinds.Ready -= KindsReady;
                FolderKinds.Ready += KindsReady;
            };
            Unloaded += (s, e) => FolderKinds.Ready -= KindsReady;
            SetDock(_key, Dock.Bottom);
            Children.Add(_key);
            Children.Add(_map);
            // What the map is drawn from may change while it is out of sight (settings, files deleted on another page) and while it is on show.
            IsVisibleChanged += (s, e) =>
            {
                AppState.I.DataChanged -= Follow;
                if (!IsVisible) return;
                AppState.I.DataChanged += Follow;
                Follow();
            };
            _map.NodeClicked += node => Picked?.Invoke(node);
            // (a tile of many small files stands for their folder, as with a click; free space has no menu)
            _map.NodeContextMenu += (_, at) =>
            {
                int node = _map.NodeAt(at);
                _zoom.Offer(node < 0 ? null : MenuOf?.Invoke(node), node, _map);
            };
            _map.Drawn += visible =>
            {
                bool seen = _lit == null || !_anyLit || visible;
                if (seen == _seen) return;
                _seen = seen;
                Dispatcher.BeginInvoke(new Action(ShowKey));
            };
            var keys = new ChartKeys(_map)
            {
                Within = node => _tree.Parent[node],
                Chosen = () => _chosen,
                Enter = node => Picked?.Invoke(node),
                In = _zoom.In,
                Out = _zoom.Up,
                Menu = (node, at) => _zoom.Offer(MenuOf?.Invoke(node), node, _map, at),
            };
            ItemMenu.SetPicked(_map, () => (_tree, keys.At));
            _map.DrillDown += _zoom.In;
            _map.ResetZoom += _zoom.Reset;
            _map.MouseWheel += (s, e) =>
            {
                e.Handled = true;
                _zoom.Turn(e.Delta, () => _map.NodeAt(e.GetPosition(_map)));
            };
        }

        /// <summary>What the map shows, over it.</summary>
        public string Title { get => _title.Text; set => _title.Text = _usualTitle = value; }
        string _usualTitle;

        /// <summary>For a map that can add files, its heading when no highlighted item is big enough to see.</summary>
        internal string BrowseTitle { get; set; }

        /// <summary>Which files are in colour, in words; what is in the list, until a page says it closer.</summary>
        internal string Lights { set => _lights = value; }
        string _lights = Words.Get("In color: what is in the list");

        /// <summary>What the map is good for while all of it is in colour.</summary>
        internal string Hint { set { _hint = value; ShowKey(); } }
        string _hint = Words.Get("Each box is a file");

        /// <summary>What there is to know of this map, under its head.</summary>
        internal NoteBar Note { get; } = new NoteBar();

        /// <summary>The page the map is on, by which it is kept whether the files that are not in colour are on it too.</summary>
        public string Page
        {
            get => _page;
            set
            {
                _page = value;
                _map.Chart = PageCharts.MapOf(value);
                ShowColoring();
            }
        }
        string _page;

        /// <summary>What its colors stand for is chosen here or in Settings, and kept.</summary>
        void ShowColoring()
        {
            var coloring = _map.Look.Coloring;
            var choice = coloring == ChartColoring.Change && _changes != null ? _byChange : Choice(coloring == ChartColoring.Change ? ColorMode.Type : ChartAppearance.ModeFor(coloring));
            _following = true;
            choice.IsChecked = true;
            _following = false;
        }
        bool _following;

        void KeepColoring(ChartColoring coloring)
        {
            if (_following || _map.Chart == ChartKind.Treemap) return;
            Settings.Current.SetChartColoring(_map.Chart, coloring);
            Settings.Current.Save();
        }
        /// <summary>Whether they are until someone chooses.</summary>
        public bool RestAtFirst { get; set; } = true;

        bool Rest
        {
            get => Settings.Current.SectionLayouts.TryGetValue(RestKey, out string kept) ? kept == "1" : RestAtFirst;
            set
            {
                Settings.Current.SectionLayouts[RestKey] = value ? "1" : "0";
                Settings.Current.Save();
                _map.LitOnly = !value;
                _map.Light(_lit);
            }
        }
        string RestKey => "map." + Page + ".Rest";

        /// <summary>More files are still being found: the others stay on the map, so that its boxes keep their places.</summary>
        internal bool Growing { get; set; }

        /// <summary>A running scan: what is not counted yet has its room in the map.</summary>
        internal bool Scanning { set => _map.Scanning = value; }

        /// <summary>More tools beside the colors.</summary>
        internal UIElementCollection Tools => _tools.Children;

        internal void AddMenu(Button menu)
        {
            OneLine.SetDrop(_title, 3);
            OneLine.SetDrop(_tools, 0);
            Tools.Add(PageBar.Free(menu));
        }

        /// <summary>The cross in the head was clicked: the page hides the pane and remembers it.</summary>
        internal event Action Closed;
        /// <summary>A file or folder of the map was clicked.</summary>
        internal event Action<int> Picked;
        /// <summary>The menu of a file or folder of the map that was right-clicked; null for none.</summary>
        internal Func<int, ContextMenu> MenuOf;

        // A tool can be displaying its own scan. Make it current only when a
        // command needs the scan, and only while this is still the same map.
        internal ContextMenu ItemCommands(MainWindow main, int node, Action<FileTree> useScan = null) =>
            ItemMenu.For(main, _tree, new[] { node }, keys: false, activate: tree =>
            {
                if (tree != _tree) return;
                if (useScan != null) useScan(tree);
                else AppState.I.SetTree(tree);
            });
        /// <summary>Shows a folder of the map alone, as a double-click does.</summary>
        internal void Open(int folder) => _zoom.In(folder);
        /// <summary>The key says which kinds of files there are.</summary>
        internal bool NamesKinds => _map.Mode == ColorMode.Type;
        internal event Action ColorsTurned;
        /// <summary>Shows all of the map again.</summary>
        internal void OpenAll() => _zoom.Reset();
        /// <summary>The scan on show: what is clicked is a place in this one.</summary>
        internal FileTree Tree => _tree;
#if TESTS
        internal int RootForTest => _root;
        internal int ZoomFolderForTest => _zoom.At;
#endif

        void Offer(string name, ColorMode mode)
        {
            var choice = new RadioButton { Content = Words.Get(name), Tag = mode, IsChecked = _map.Mode == mode };
            choice.Checked += (s, e) =>
            {
                _map.Mode = mode;
                KeepColoring(mode == ColorMode.Type ? ChartColoring.FileTypes : mode == ColorMode.Age ? ChartColoring.Activity : ChartColoring.Items);
                ShowFolder();
                ShowKey();
                ColorsTurned?.Invoke();
            };
            _color.Choices.Add(choice);
        }

        /// <summary>The folder the map is of; the same one again changes nothing, unless its files did.</summary>
        internal void Show(FileTree tree, int root)
        {
            if (_tree == tree && _root == root)
            {
                Follow();
                return;
            }
            LeaveChanges();
            if (_tree != tree) _lit = null;
            _tree = tree;
            _root = root;
            _zoom.Start(tree, root);
            ShowFolder();
            ShowKey();
        }

        /// <summary>Lets go of the scan, with its page.</summary>
        internal void Clear()
        {
            StopLighting();
            LeaveChanges();
            _sums.Drop();
            _tree = null;
            _lit = null;
            _zoom.Start(null, -1);
            _map.SetData(null, -1);
            _chips.Start(_map);   // (it would hold on to the scan its colors stood for)
        }

        /// <summary>Draws the map again when files were deleted, or sizes or colors are shown another way.</summary>
        void Follow()
        {
            if (_tree == null || Now == _drawn) return;
            _zoom.StayAlive();
            ShowColoring();
            ShowFolder();
            ShowKey();
        }

        (int, SizeMetric, int, string) Now => (_tree.Version, _tree.Metric, Format.SizeFormatKey, _map.Look.LookNow);

        void ShowFolder()
        {
            _drawn = Now;
            _map.Light(_lit, refresh: false);
            _map.Zoomed = _zoom.On;
            _map.SetData(_tree, _zoom.At, LookOfChanges());
        }

        /// <summary>The files and folders of the list, in colour; none given, all of the map is.  Until it is worked out which they are
        /// the map stays as it was; only the last ones given are shown.</summary>
        /// <param name="apart">They may be gone through on another thread.</param>
        internal void Light(IEnumerable<int> nodes, bool apart = false) => StartLighting(nodes, apart, null);

        /// <summary>Let a long search stop even where it has no matching nodes to return yet.</summary>
        internal void LightFrom(Func<CancellationToken, IEnumerable<int>> find) => StartLighting(null, true, find);

        async void StartLighting(IEnumerable<int> nodes, bool apart, Func<CancellationToken, IEnumerable<int>> find)
        {
            StopLighting();
            if (_tree == null) return;
            if (find == null && nodes is (null or ICollection<int> { Count: 0 }))
            {
                Show(nodes == null ? null : new Lit { Nodes = new BitArray(0), Kinds = Array.Empty<FileCategory>() });
                return;
            }
            var stop = _lighting = new CancellationTokenSource();
            var (tree, root, given) = (_tree, _root, apart ? nodes : nodes as IList<int> ?? nodes.ToArray());
            Lit lit = null;
            async Task Work()
            {
                await Dispatcher.Yield(DispatcherPriority.Loaded);   // (once the list the files are from is drawn)
                lit = await Task.Run(() => Gather(tree, root, find == null ? given : find(stop.Token), stop.Token), stop.Token);
            }
            try { await (Lighting = Work()); }
            catch (Exception) when (stop.IsCancellationRequested) { return; }
            if (!stop.IsCancellationRequested && tree == _tree && root == _root) Show(lit);
        }

        // Stop deferred enumeration before a list changes in place or its map goes away.
        internal void StopLighting()
        {
            _lighting?.Cancel();
            _lighting = null;
            _previewing?.Cancel();
            Lighting = Task.CompletedTask;
        }

        /// <summary>Only these in color while the mouse rests on what stands for them; none given, what was before.  The key and the words over
        /// the map stay, and so do its boxes: where the others are left out of it, nothing changes.</summary>
        internal async void Preview(Func<CancellationToken, IEnumerable<int>> find)
        {
            _previewing?.Cancel();
            _previewing = null;
            if (find == null || _tree == null || _changes != null || _lit != null && !Rest && !Growing)
            {
                if (!_previewed) return;
                _previewed = false;
                _map.Spot(_chips.Alone);
                _map.Light(_lit, folders: _litFolders);
                return;
            }
            var stop = _previewing = new CancellationTokenSource();
            var (tree, root) = (_tree, _root);
            Lit lit;
            try { lit = await Task.Run(() => Gather(tree, root, find(stop.Token), stop.Token), stop.Token); }
            catch (Exception) when (stop.IsCancellationRequested) { return; }
            if (stop.IsCancellationRequested || tree != _tree || root != _root) return;
            _previewed = true;
            _map.LitOnly = false;
            _map.Spot(null);
            _map.Light(lit.Nodes, folders: lit.Folders);
        }

        CancellationTokenSource _previewing;
        bool _previewed;
        FileTree.LitFolders _litFolders;

        CancellationTokenSource _lighting;
        internal Task Lighting { get; private set; } = Task.CompletedTask;

        /// <summary>Until what was lit last is on the screen.</summary>
        internal async Task Painted()
        {
            await Lighting;
            await _map.Lighting;
            await Dispatcher.Yield(DispatcherPriority.Background);
        }

        internal void Show(Lit lit)
        {
            StopLighting();
            if (_tree == null || lit == null && _lit == null && !_previewed) return;   // (all of it is in colour already)
            if (_previewed) _map.Spot(_chips.Alone);
            _previewed = false;
            (_lit, _litFolders, _kinds, _litSums) = (lit?.Nodes, lit?.Folders, lit?.Kinds ?? Array.Empty<FileCategory>(), lit?.Sums);
            (_anyLit, _seen) = (lit?.Any == true, true);
            ShowKey();
            _map.BrowseWhenDim = BrowseTitle != null && _anyLit;
            _map.LitOnly = !Growing && !Rest;
            _map.Light(_lit, folders: lit?.Folders);
        }

        /// <summary>What is to be in colour, how much of each folder that is, and its main kinds.</summary>
        internal sealed class Lit
        {
            internal BitArray Nodes;
            internal FileTree.LitFolders Folders;
            internal bool Any;
            internal FileCategory[] Kinds;
            internal long[] Sums;   // of all kinds; null where not everything was counted
        }

        /// <summary>Works out what <see cref="Show(Lit)"/> shows, on any thread.</summary>
        internal static Lit Gather(FileTree tree, int root, IEnumerable<int> nodes, CancellationToken stop = default)
        {
            stop.ThrowIfCancellationRequested();
            bool whole = root == tree.Root && tree.AllReachable;
            var lit = new Lit { Nodes = new BitArray(tree.Count) };
            var kinds = new long[(int)FileCategory.Folder + 1];
            var pending = new Queue<int>();
            int read = 0;
            foreach (int node in nodes)
            {
                if ((++read & 65535) == 0) stop.ThrowIfCancellationRequested();
                if ((uint)node >= (uint)lit.Nodes.Length || lit.Nodes[node]) continue;
                lit.Nodes[node] = lit.Any = true;
                if (tree.IsDir(node) ? pending.Count >= Counted : tree.MetricOf(node) <= 0) continue;
                if (!whole && !tree.IsAncestorOrSelf(root, node)) continue;
                if (tree.IsDir(node)) pending.Enqueue(node);
                else kinds[(int)TreemapChart.KindOf(tree, node)] += tree.MetricOf(node);
            }
            // (every file is counted: the first of a long list can all be small.  Of a folder, the files in it have the colours:
            // all that is listed side by side, one level after another)
            for (int counted = 0; pending.Count > 0 && counted < Counted; counted++)
            {
                int node = pending.Dequeue();
                if (!tree.IsDir(node)) kinds[(int)TreemapChart.KindOf(tree, node)] += tree.MetricOf(node);
                else for (int k = 0; k < tree.ChildCount[node] && pending.Count < Counted; k++) pending.Enqueue(tree.ChildList[tree.ChildStart[node] + k]);
            }
            if (lit.Any) lit.Folders = new FileTree.LitFolders(tree, lit.Nodes, stop);
            if (lit.Any && kinds.Sum() == lit.Folders.Bytes(root)) lit.Sums = kinds;
            lit.Kinds = Enumerable.Range(0, kinds.Length).Where(kind => kinds[kind] > 0).OrderByDescending(kind => kinds[kind]).Take(MostKinds).Select(kind => (FileCategory)kind).ToArray();
            return lit;
        }

        /// <summary>Which kinds of files there are is known now (told on a background thread).</summary>
        void KindsReady(FileTree tree) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (tree == _tree) ShowKey();
        }));

        /// <summary>Says something in place of the key, as long as the mouse rests on what it is about; null for the key again.</summary>
        internal void Tell(string words)
        {
            if (_told == words) return;
            _told = words;
            ShowKey();
        }
        string _told;

        void ShowKey()
        {
            if (_told != null)
            {
                _key.Say(_told);
                return;
            }
            if (_changes != null)
            {
                ShowKeyOfChanges();
                return;
            }
            bool all = _lit == null;
            bool browse = !all && !_seen && _map.BrowseWhenDim && Rest;
            _chips.Start(_map, _tree, _map.Mode);
            _title.Text = browse ? BrowseTitle : _usualTitle;
            _key.Say(all || browse ? _hint : _seen ? _lights : Words.Get("Nothing in color here: it is too small to see, or elsewhere"), all ? 1 : 0);
            int drop = 2;
            var colors = _map.Look;
            if (all || browse || _seen) AddColors();
            if (!all && !Growing) _key.AddRest(1, Rest, shown => Rest = shown);

            void AddColors()
            {
                if (_map.Mode == ColorMode.Type)
                {
                    var sums = !all && !browse ? _litSums : _tree == null ? null : _sums.In(_tree, _zoom.At, ShowKey);
                    var there = !all && !browse ? _kinds : sums == null ? (IEnumerable<FileCategory>)FileTypes.All : FolderKinds.Largest(sums);
                    foreach (var kind in there) AddKind(colors.TypeColour(kind), kind, sums, drop++);
                }
                else if (_map.Mode == ColorMode.Age)
                    for (int i = 0; i < FileTypes.AgeBucketNames.Length; i++) AddChip(colors.AgeColour(i), Words.Get(FileTypes.AgeBucketNames[i]), null, null, drop++);
            }
        }

        void AddKind(uint color, FileCategory kind, long[] sums, int drop) =>
            AddChip(color, Words.Get(FileTypes.ShortName(kind)), KindSums.Share(sums, kind), sums == null ? null : Format.Bytes(sums[(int)kind]), drop);

        void AddChip(uint color, string name, string much, string tip, int drop) =>
            _key.Add(_chips.Chip(color, MapKey.Swatch(new SolidColorBrush(Visuals.FromArgb(color))), name, much, tip), drop);

        /// <summary>Outlines what the mouse rests on in the list; -1 for nothing.</summary>
        internal void Point(int node) => RowOnChart.Outline(_map, _tree, _root, node);

        /// <summary>The same for several files at once (<see cref="TreemapChart.ShowSet"/>).</summary>
        internal void PointAt(IEnumerable<int> nodes, int one)
        {
            if (_map.IsVisible) _map.ShowSet(nodes, one);
        }

        /// <summary>The folder it is opened at.</summary>
        internal int Folder => _zoom.At;

        /// <summary>Marks what is chosen in the list; -1 for nothing.</summary>
        internal void Choose(int node)
        {
            _chosen = node;
            _zoom.See(node);
            _map.SetHighlight(node);
        }

#if TESTS
        internal TreemapChart ChartForTest => _map;
        internal bool RestForTest { set { Rest = value; ShowKey(); } }
        internal void ClickForTest(int node) => Picked?.Invoke(node);
        internal KeyLights KeyForTest => _chips;
        internal string ToldForTest => _told;
        internal bool PreviewedForTest => _previewed;
#endif
    }
}
