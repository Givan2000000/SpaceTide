using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.UI.Controls;
using static Spacetide.Core.FileErasure;

namespace Spacetide.UI.Views
{
    internal partial class DeleteFilesView : UserControl, IActivatable, IDetachable, IPageBar, IPageMenu, IRefreshable, IHoldsWork
#if TESTS
        , IRenderPrep
#endif
    {
        readonly MainWindow _main;
        Dictionary<ListedPath, Target> _queue = new Dictionary<ListedPath, Target>();
        readonly DriveRoom _drives = new DriveRoom();
        readonly Figure _amount = new Figure(Words.Get("To delete")), _free = new Figure(Words.Get("Free after")), _old = new Figure(Words.Get("Not changed for 6 months"));
        CancellationTokenSource _stop, _reviewStop;
        bool _adding, _figuresDue;
        /// <summary>The run whose result is on show, where the Recycle Bin can give it back: its file in the history.</summary>
        (string File, DateTime When, string Title) _undo;
        /// <summary>What it took off the list, which its Undo gives back.</summary>
        Target[] _taken;
        /// <summary>That run, where it moved something to the Recycle Bin, and what it left: the result is told anew once the bin is emptied from here.</summary>
        (Went Went, HashSet<string> Left) _recycled;
        /// <summary>Windows cannot move to the Recycle Bin what that run left: it can only be deleted for good.</summary>
        bool _noBin;
        /// <summary>What that run deleted is not in the Recycle Bin.</summary>
        bool _forGood;
        internal SearchBox Filter => Picked.Filters.Names;
        internal SizePicker SizeFilter => Picked.Filters.Sizes;
#if TESTS
        // (the checks look at the list through the page)
        internal RangeList Files => Picked.Files;
        internal IEnumerable<Target> Listed => Files.Items.Cast<QueueRow>().Select(row => (Target)row.Item);
        internal Panel ListTools => Picked.ListTools;
        internal Button ClearList => Picked.ClearList;
        internal TextBlock Status => Picked.Status;
        internal StackPanel EmptyPreview => Picked.EmptyPreview;
        internal GridViewColumn SizeColumn => Picked.SizeColumn;
#endif
        Method Choice => ToBin.IsChecked == true ? Method.Recycle : Method.Delete + MethodPicker.Choices.IndexOf(MethodPicker.Choices.First(c => c.IsChecked == true));

#if TESTS
        /// <summary>Chooses as two clicks do: where the items go, and then the method.</summary>
        internal void Choose(Method method)
        {
            (method == Method.Recycle ? ToBin : ForGood).IsChecked = true;
            if (method != Method.Recycle) MethodPicker.Choices[method - Method.Delete].IsChecked = true;
        }
#endif

        internal DeleteFilesView(MainWindow main)
        {
            Target.Say = (files, folders) => files < 0 ? Words.Get("File") : ToolList.Contents(files, folders);     // the list's "3 files, 1 subfolder", in the reader's language
            InitializeComponent();
            DeleteChoice.Fill(MethodPicker);
            ToolList.NoSecondClick(After);
            UndoRun.ToolTip += " (Ctrl+Z)";
            Bar.Undo = () => UndoRun;
            _main = main;
            Figures.Children.Add(_amount);
            Figures.Children.Add(_free);
            Figures.Children.Add(_old);
            // the list is the one Copy / Move has: what is picked is kept here, what is seen and done in it is there
            Picked.ResultActions(After);
            Picked.Init(this, "delete", _queue, queue => _queue = queue, () => !_adding && _stop == null, item => item.Key, path => path, StringComparer.Ordinal);
            Picked.CheckWith(Look, busy => { _adding = busy; UpdateBar(); }, takeAll: true, known: FromScan, from: (item, tree, node) => PreviewFolder(tree, node, tree.GetPath(node)));
            Picked.AddRequested += () => Add_Click(null, null);
            Picked.PathsGiven += paths => { _ = AddPaths(paths); };
            Picked.OfferCleared(_main);
            Picked.OfferAction(Review, "IcTrash");
            Picked.Changed += UpdateBar;
            // Make room for the next filter immediately, before its results arrive.
            Picked.Filters.Changed += () => _figuresTurn++;
            Picked.Missing.InsideWanted += folder => { SearchLocation = folder; Add_Click(null, null); };
            foreach (var choice in MethodPicker.Choices.Skip(Method.Zero - Method.Delete))
                choice.ToolTip += " " + Words.Get("Each pass writes the whole file. SSDs, worn hard disks, restore points and backups can keep earlier copies.");
            foreach (var choice in MethodPicker.Choices.Append(ToBin).Append(ForGood)) choice.Checked += (s, e) => ShowOptions();
            Passes.TextChanged += (s, e) => UpdateBar();
            OverwriteOptions.FillMenu = OptionsMenu;
            SizeFilter.ToolTip = Words.Get("Filter the listed items by size. A folder’s size includes its contents.");
            Panes.SideChanged += UpdateBar;
            Map.Closed += () => Panes.SideOpen = false;
            Map.Hint = Words.Get("Click a file to add it to the list");
            Map.BrowseTitle = Words.Get("Add from the map");
            Map.Picked += node =>
            {
                if (_stop != null || _adding || Picked.Outcome != null) return;
                _clicked = Map.Tree.GetPath(node);
                if (Picked.Choose(_clicked)) return;
                // (many small files are one tile, which stands for their folder: that is opened, never listed whole by a click)
                if (Map.Tree.IsDir(node)) Map.Open(node);
                else _ = AddFromMap(node);
            };
            RowOnChart.Follow(Picked.Files, row => row is QueueRow item && Map.Tree is FileTree tree ? tree.FindByPath(item.Path) : -1, Map.Point);
            Map.MenuOf = node => Picked.MenuAt(Map.Tree.GetPath(node)) ?? Map.ItemCommands(_main, node);
            _unwatch = AppState.I.Watch(onTree: FiguresLater);
            _drives.Known += FiguresLater;
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible) FiguresLater();
                else _figuresTurn++;   // stop a map lookup that is already running
            };
            ShowOptions();
            Refilter();
        }

        public PageBar Bar => Picked.Bar;

        public void FillMenu(PageMenu menu)
        {
            Panes.Offer(menu);
            menu.Line();
            Picked.FillMenu(menu, _main);
        }

        public void Activated()
        {
            _drives.Forget();
            Picked.Activated();
            UpdateBar();
        }

        async System.Threading.Tasks.Task AddFromMap(int node)
        {
            string path = Map.Tree.GetPath(node);
            await AddSelection(Map.Tree, new[] { node });
            Picked.Choose(path);
        }

        void CloseMap_Click(object sender, RoutedEventArgs e) => Panes.SideOpen = false;

        readonly Action _unwatch;

        internal int JobNumber;
        internal string JobSummary;
        internal bool ListBusy => _stop != null || _adding;
        public bool HoldsWork => Picked.Total > 0 || Picked.Outcome != null;

        public void Detach()
        {
            _unwatch();
            _reviewStop?.Cancel();
            _stop?.Cancel();
            Picked.StopCheck();
        }

        /// <summary>What stands beside the method, as a menu.</summary>
        void OptionsMenu(ItemCollection entries)
        {
            var menu = new PageMenu(entries);
            if (PassOptions.Visibility == Visibility.Visible)
            {
                TryPasses(out int now);
                var passes = menu.Sub($"{Words.Get("Overwrite passes")} ({Passes.Text})");
                foreach (int count in new[] { 1, 2, 3, 5, 7, 10, 20, MaxPasses }.Append(now).Where(count => count is > 0 and <= MaxPasses).Distinct().OrderBy(count => count))
                    passes.Choice(count.ToString(), count == now, () => Passes.Text = count.ToString());
            }
            if (Verify.Visibility == Visibility.Visible)
                menu.Add((string)Verify.Content, () => Verify.IsChecked = Verify.IsChecked != true, on: Verify.IsChecked == true, tip: (string)Verify.ToolTip);
            else menu.Add(RequiredVerify.Text, () => { }, on: true, tip: (string)RequiredVerify.ToolTip, enabled: false);
        }

        void ShowOptions()
        {
            var method = Choice;
            bool overwrite = method >= Method.Zero;
            MethodPicker.Visibility = method == Method.Recycle ? Visibility.Collapsed : Visibility.Visible;
            if (method != Method.Recycle) MethodPicker.ToolTip = MethodPicker.Choices[method - Method.Delete].ToolTip;
            Verify.Visibility = overwrite && method != Method.ThreePass ? Visibility.Visible : Visibility.Collapsed;
            RequiredVerify.Visibility = method == Method.ThreePass ? Visibility.Visible : Visibility.Collapsed;
            PassOptions.Visibility = overwrite && FixedPasses(method) == 0 ? Visibility.Visible : Visibility.Collapsed;
            OverwriteOptions.Visibility = overwrite ? Visibility.Visible : Visibility.Collapsed;
            UpdateBar();
        }

#if TESTS
        /// <summary>The page with something in its list, for a picture: "preview", or one of its states.</summary>
        public void PrepareForRender(string action)
        {
            if (action is not ("preview" or "chosen" or "filtered" or "permanent" or "overwrite" or "confirm" or "confirm-recycle" or "done" or "emptied" or "in-part" or "left-out") || AppState.I.Tree == null) return;
            var tree = AppState.I.Tree;
            var files = Enumerable.Range(1, tree.Count - 1).Where(n => tree.IsAlive(n) && !tree.IsDir(n) && Safety.CanDelete(tree, n, out _))
                .OrderByDescending(n => tree.Size[n]).Skip(20).Where((n, i) => i % 3 == 0).Take(9);
            foreach (int n in files) Add(new Target(tree.GetPath(n), Info(tree.Size[n], tree.Modified[n]), tree.Alloc[n]));
            int folder = Enumerable.Range(1, tree.Count - 1).Where(n => tree.IsDir(n) && tree.IsAlive(n) && tree.Files[n] > 100 && tree.Size[n] > 1L << 30 && Safety.CanDelete(tree, n, out _))
                .OrderBy(n => tree.Size[n]).First();
            Add(Target.Preview(tree.GetPath(folder), default, tree, folder));
            Refilter();
            if (action == "chosen") Files.Pick(Enumerable.Range(0, Files.Items.Count).Where(i => i % 3 == 0));
            if (action == "filtered") Filter.Text = "*.mp4";
            if (action == "permanent") Choose(Method.Delete);
            if (action == "overwrite") Choose(Method.Random);
            if (action == "confirm") Choose(Method.ThreePass);
            if (action is "confirm" or "confirm-recycle") Asked(Picked.Batch<Target>().ToArray(), 0, 0, new DeleteChoice(Choice, action == "confirm" ? 3 : 1, verify: true));
            if (action == "left-out")
                Picked.ShowLeftOut(new List<(string, bool, string)>
                {
                    (@"C:\Windows", true, CopyStatus.Sentence(Safety.WhyKept(Safety.WindowsDir, true))),
                    (@"C:\Users\Alex\Documents", true, CopyStatus.Sentence("SpaceTide protects this Windows or profile folder. Open it and select individual items inside.")),
                }, 2, true, _main);
            Picked.DrawMenu(this);
            if (action is not ("done" or "emptied" or "in-part")) return;
            var items = _queue.Values.OrderByDescending(item => item.Bytes).ToArray();
            var part = _queue[tree.GetPath(folder)];
            _queue.Clear();
            _queue.Add(items[1].Path, items[1]);
            Refilter();
            if (action == "in-part")
            {
                var rest = new[] { items.Last(item => !item.IsFolder) };
                _forGood = true;
                Show(Result(new Went
                {
                    Method = Method.Delete, Done = items.Where(item => item != part && item != rest[0]).ToArray(), Left = Array.Empty<Target>(), Reason = item => null,
                    Parts = new[] { (part, part.FileCount - 1L, part.Bytes - rest[0].Bytes, rest[0]) }, Stayed = rest.Select(item => (item.Path, ShellRecycle.InUse)).ToList(), StayedCount = 1,
                    Files = part.FileCount + items.Length - 2, Bytes = items.Sum(item => item.Bytes) - rest[0].Bytes, Took = TimeSpan.FromMilliseconds(2604)
                }), null);
                return;
            }
            _undo = ("-", DateTime.Now, "");
            var went = new Went
            {
                Done = items.Skip(2).ToArray(), Permanent = items.Take(1).ToArray(), Left = items.Skip(1).Take(1).ToArray(),
                Reason = item => ShellRecycle.InUse, Took = TimeSpan.FromMilliseconds(604)
            };
            Show(Result(went), null, recycled: went);
            if (action == "emptied") ShowEmptied(went, null);

            void Add(Target item) => _queue[item.Path] = item;
            Core.Duplicates.RawFiles.BY_HANDLE_FILE_INFORMATION Info(long size, long modified) =>
                new Core.Duplicates.RawFiles.BY_HANDLE_FILE_INFORMATION { SizeLow = (uint)size, SizeHigh = (uint)(size >> 32), LastWriteTime = modified };
        }
#endif

        internal void ExclusionsChanged()
        {
            if (_stop != null || _adding) return;   // (done after that)
            var rules = IgnoredPaths.Current;
            foreach (var key in _queue.Keys.Where(k => rules.Below(k.Full)).ToList()) _queue.Remove(key);
            Picked.Relist();
        }

        void Refilter() => Picked.Refresh();

        bool TryPasses(out int passes)
        {
            passes = FixedPasses(Choice);
            if (passes != 0) return true;
            passes = 1;
            return Choice is Method.Recycle or Method.Delete ||
                int.TryParse(Passes.Text, out passes) && passes >= 1 && passes <= MaxPasses;
        }

        void UpdateBar()
        {
            if (_main == null || _stop != null) return;
            bool valid = TryPasses(out _);
            int count = Picked.BatchCount;
            Review.IsEnabled = count > 0 && valid && !_adding;
            Review.Content = count == 0 ? Words.Get("Delete…") : string.Format(Words.Get("Delete {0}…"), Picked.BatchLabel);   // (how is chosen beside it, and the question says it)
            PassProblem.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
            bool done = Picked.Outcome != null;
            if (!done) (_taken, _recycled) = (null, default);
            Before.Visibility = done ? Visibility.Collapsed : Visibility.Visible;
            After.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
            FiguresLater();
        }

        // Once for all that changes in one go, and not while the page is out of sight: a long selection adds up every item.
        void FiguresLater()
        {
            if (_figuresDue || !IsVisible) return;
            _figuresDue = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _figuresDue = false;
                // A scan can change just before another page opens, in the same turn of the dispatcher.
                if (IsVisible && _stop == null) ShowFigures();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        /// <summary>What the figures and the map say of a batch.</summary>
        sealed class Figured
        {
            internal Target[] Largest;
            internal (string Path, long OnDisk) Most;     // the drive most of it is on
            internal int Old;
            internal long Untouched;
            internal int[] There;                         // what of it is in the scan of the map, and what is not
            internal Target[] Absent;
            internal int Folder;
            internal MapPane.Lit Lit;
        }

        /// <summary>Where the items of the list are in the scan of the map, by their numbers: 0 is not looked up yet, else the place
        /// and 2 more.  A filter goes through the same items at every key.</summary>
        int[] PlacesIn(FileTree tree, PickedItems items)
        {
            if (_places.Of != items || _places.In?.Target != tree || _places.Version != tree.Version)
                _places = (items, new WeakReference(tree), tree.Version, new int[items.Count]);
            return _places.Found;
        }

        (PickedItems Of, WeakReference In, int Version, int[] Found) _places;

        Figured Figure(Target[] batch, FileTree tree, int[] numbers, int[] places, int turn)
        {
            var largest = new List<Target>();
            var all = new Figured { Most = MostOn(batch) };
            long since = DateTime.UtcNow.AddMonths(-6).ToFileTimeUtc();
            foreach (var item in batch)
            {
                if (item.Modified > 0 && item.Modified < since) { all.Old++; all.Untouched += item.Bytes; }
                int at = largest.Count;
                while (at > 0 && largest[at - 1].Bytes < item.Bytes) at--;
                if (at < 12) largest.Insert(at, item);
                if (largest.Count > 12) largest.RemoveAt(12);
            }
            all.Largest = largest.ToArray();
            if (tree == null) return all;
            int Of(int i)
            {
                ref int place = ref places[numbers[i]];
                if (place == 0) place = (tree.FindByPath(batch[i].Path) is int node && node >= 0 && tree.IsAlive(node) ? node : -1) + 2;
                return place - 2;
            }
            if (batch.Length >= Many)
            {
                const int block = 256;
                Parallel.For(0, 1 + (batch.Length - 1) / block, (part, state) =>
                {
                    if (turn != _figuresTurn) { state.Stop(); return; }
                    int start = part * block, end = start + Math.Min(block, batch.Length - start);
                    string folder = null;
                    int parent = -1;
                    for (int i = start; i < end; i++)
                    {
                        ref int place = ref places[numbers[i]];
                        if (place != 0) continue;
                        int node = batch[i].Key.FindIn(tree, ref folder, ref parent);
                        place = node >= 0 && tree.IsAlive(node) ? node + 2 : 1;
                    }
                });
                if (turn != _figuresTurn) return null;
            }
            all.There = Enumerable.Range(0, batch.Length).Select(Of).Where(node => node >= 0).ToArray();
            all.Absent = batch.Where((item, i) => Of(i) < 0).ToArray();
            if (all.There.Length > 0) (all.Folder, all.Lit) = (FolderOf(tree, all.There), MapPane.Gather(tree, tree.Root, all.There));
            return all;
        }

        const int Many = 4096;
        volatile int _figuresTurn;   // changed only on the window thread, read by lookup workers

        /// <summary>How much it is, what the drive has free afterwards, and how much of it nobody touched for long.</summary>
        async void ShowFigures()
        {
            if (Picked.Filtering) return;   // (it says when it is done)
            int turn = ++_figuresTurn;
            if (_places.Of != Picked.Items) _places = default;   // a replaced list is not kept for its places
            var (sum, items, numbers) = (Picked.BatchSum, Picked.Items, Picked.BatchNumbers);
            bool done = Picked.Outcome != null;
            var tree = MapScan();
            Figured all = null;
            // (hundreds of thousands take a moment, which the window must not stand still for)
            Task<T> Away<T>(Func<T> work) => numbers.Length < Many ? Task.FromResult(work()) : Task.Run(work);
            if (numbers.Length >= Many)
            {
                await Dispatcher.Yield(DispatcherPriority.Loaded);   // (once the list is drawn)
                if (turn != _figuresTurn || _stop != null || items != Picked.Items) return;
            }
            var batch = await Away(() => Array.ConvertAll(numbers, i => (Target)items[i]));
            // Clear or another selection can finish while the rows are gathered. Do not
            // put the previous list back into the map cache after it has been released.
            if (turn != _figuresTurn || _stop != null || items != Picked.Items) return;
            for (bool again = true; again && batch.Length > 0;)
            {
                int version = tree?.Version ?? 0;
                var places = tree == null ? null : PlacesIn(tree, items);
                all = await Away(() => Figure(batch, tree, numbers, places, turn));
                if (turn != _figuresTurn || _stop != null) return;
                if (tree != null && tree.Version != version) { FiguresLater(); return; }
                var other = all.There?.Length == 0 ? ToolFileSource.FindIndexed(FileTree.FolderOf(batch[0].Path), null, out _) : null;
                again = other != null && other != tree;
                if (again) tree = other;
            }
            Figures.Visibility = Picked.Total > 0 && !done ? Visibility.Visible : Visibility.Collapsed;
            ShowMap(batch, tree, all);
            Freed.Text = "";
            if (done) { ShowFreed(); return; }
            if (batch.Length == 0)
            {
                foreach (var figure in new[] { _amount, _free, _old }) figure.ShowNone();
                return;
            }
            _amount.Show(sum.Size, ToolList.Items(sum.Count, sum.Folders) + (sum.Folders > 0 ? ", " + ToolList.Count(sum.Files, "file", "files") : ""));
            _amount.Picture.Bars(Array.ConvertAll(all.Largest, item => (double)item.Bytes), inks: Array.ConvertAll(all.Largest, item => Visuals.CategoryBrush(QueueRow.KindOf(item, out _))));

            var (drive, after) = Freeing(all.Most);
            bool bin = Choice == Method.Recycle;
            _free.Visibility = drive == null ? Visibility.Collapsed : Visibility.Visible;
            if (drive != null)
            {
                string letter = DriveRoom.Short(drive), now = Format.Bytes(drive.FreeBytes);
                _free.Caption = string.Format(bin ? Words.Get("Free on {0} when emptied") + "|" + Words.Get("Free on {0} after") : Words.Get("Free on {0} after"), letter);
                _free.Show(Format.Bytes(after), string.Format(Words.Get("{0} free now"), now), "Success",
                    bin ? string.Format(Words.Get("Free on {0} once the Recycle Bin is empty"), letter) : null);
                _free.Picture.FreeRoom(drive.FreeBytes, after - drive.FreeBytes);
                // (beside the figures the strip need not say it again)
                Freed.Text = Panes.SideShown ? "" : RoomText(all.Most);
            }

            _old.Show(Format.Bytes(all.Untouched), string.Format(Words.Get("{0} of these items"), all.Old.ToString("N0")));
            _old.Picture.Ring(sum.Bytes > 0 ? all.Untouched / (double)sum.Bytes : 0);
        }

        /// <summary>The drive most of it is on, and what is free there once it is gone.</summary>
        (VolumeInfo Drive, long After) Freeing(Target[] batch) => Freeing(MostOn(batch));

        (VolumeInfo Drive, long After) Freeing((string Path, long OnDisk) most)
        {
            var drive = _drives.Of(most.Path);
            return (drive, drive == null ? 0 : Math.Min(drive.TotalBytes, drive.FreeBytes + most.OnDisk));
        }

        static (string Path, long OnDisk) MostOn(Target[] batch)
        {
            var on = new Dictionary<char, (string Path, long OnDisk)>();
            foreach (var item in batch)
            {
                char drive = char.ToUpperInvariant(item.Key.First);
                on[drive] = on.TryGetValue(drive, out var sum) ? (sum.Path, sum.OnDisk + item.OnDisk) : (item.Path, item.OnDisk);
            }
            return on.Values.OrderByDescending(sum => sum.OnDisk).First();
        }

        string RoomText((string Path, long OnDisk) most) => RoomText(most, Choice == Method.Recycle);

        string RoomText((string Path, long OnDisk) most, bool bin)
        {
            var (drive, after) = Freeing(most);
            return drive == null ? null : DriveRoom.After(drive, after - drive.FreeBytes, bin);
        }

        string _clicked;        // on the map, last
        int _framed = -1;       // the folder the map was opened at

        /// <summary>The open scan, or the latest there is.</summary>
        FileTree MapScan()
        {
            FileTree Ready(FileTree scan) => scan?.LiveSession == null ? scan : null;
            return !Panes.SideShown ? null : Ready(AppState.I.Tree) ?? AppState.I.Trees.Values.Where(scan => Ready(scan) != null).OrderByDescending(scan => scan.ScannedAt).FirstOrDefault();
        }

        /// <summary>The batch in colour on the map of the open scan, or of another one that has it, opened at the folder all of the
        /// list is in: in the map of a whole drive a few files would not be seen.  With none of them left it shows everything again.</summary>
        void ShowMap(Target[] batch, FileTree tree, Figured all)
        {
            Map.Visibility = tree != null ? Visibility.Visible : Visibility.Collapsed;
            NoMap.Visibility = tree != null ? Visibility.Collapsed : Visibility.Visible;
            if (tree == null) return;
            int there = all?.There.Length ?? 0;
            bool hidden = batch.Length == 0 && Picked.Total > 0 && Picked.Outcome == null;   // (by the filters: the list is not empty)
            Map.Title = there == 0 && !hidden ? Map.BrowseTitle : Words.Get("Where the listed items are");
            Map.Lights = Words.Get(Picked.Chosen ? "In color: what is chosen in the list" : "In color: what is in the list. Click another file to add it.");
            if (Map.Tree != tree) _framed = -1;
            Map.Show(tree, tree.Root);
            Map.Show(hidden ? MapPane.Gather(tree, tree.Root, Array.Empty<int>()) : all?.Lit);
            // (it does not move for a choice among the listed, nor under the pointer of who adds from it)
            if (there > 0 && batch.Length == Picked.Total && all.Folder != _framed)
            {
                _framed = all.Folder;
                if (_clicked == null || !Array.Exists(batch, item => item.Key.Equals(_clicked))) Map.Open(all.Folder);
            }
            // (once, when the last of them leaves the list: who looks for something to add may zoom in with the list empty)
            else if (there == 0 && batch.Length == Picked.Total && _framed >= 0)
            {
                _framed = -1;
                Map.OpenAll();
            }
            if (there > 0) _clicked = null;

            int missing = batch.Length - there;
            if (missing == 0) { Map.Note.Show(null); return; }
            var parts = ScanSet.Parts(tree.Target);
            bool would = all.Absent.Take(1000).Any(item => parts.Any(part => ScanSet.Contains(part, item.Path)));   // (what is elsewhere no refresh brings)
            Map.Note.Show(string.Format(Words.Get("Not in this scan: {0}"), ToolList.Items(missing, all.Absent.Count(item => item.IsFolder))), would && _main.CanUpdate(tree) ? Words.Get("Refresh scan") : null, async () =>
            {
                await _main.UpdateScan(tree);
                FiguresLater();
            });
        }

        /// <summary>The folder all of these are in; a folder alone in the list that is next to nothing there is shown from inside.</summary>
        static int FolderOf(FileTree tree, int[] nodes)
        {
            int Above(int node) => node == tree.Root ? node : tree.Parent[node];
            int around = Above(nodes[0]);
            foreach (int node in nodes)
            {
                if (around == tree.Root) break;
                while (!tree.IsAncestorOrSelf(around, Above(node))) around = Above(around);
            }
            return nodes.Length == 1 && tree.ChildCount[nodes[0]] > 0 && tree.MetricOf(nodes[0]) < tree.MetricOf(around) / 2000 ? nodes[0] : around;
        }

        // ------------------------------------------------------------------ what a run did

        /// <summary>What a run did with each item, in words.</summary>
        static Outcome Result(Went went)
        {
            bool bin = went.Method == Method.Recycle, stopped = went.Stopped;
            var (done, permanent, left, parts) = (went.Done, went.Permanent, went.Left, went.Parts);
            string Label(Target[] items) => ToolList.Items(items.Length, items.Count(item => item.IsFolder));
            string notDone = Words.Get(bin ? "Not moved" : "Not deleted");
            string Was(IPickedItem item) => FileTree.FolderOf(item.Path);
            var outcome = new Outcome { Took = went.Took, Places = Words.Get("Original location") };
            // (with a folder that went in part, it is the files that count)
            var some = parts.Where(part => part.Still != part.Was).ToArray();
            if (some.Length > 0) outcome.Title = (stopped ? Words.Get("Stopped.") + " " : "") + string.Format(Words.Get("Deleted {0}, {1}"), ToolList.Count(went.Files, "file", "files"), Format.Bytes(went.Bytes));
            else outcome.Title = done.Length + permanent.Length == 0 ? Words.Get(stopped ? bin ? "Stopped. Nothing was moved." : "Stopped. Nothing was deleted." : bin ? "Nothing was moved" : "Nothing was deleted") :
                (stopped ? Words.Get("Stopped.") + " " : "") + string.Format(Words.Get(bin ? "Moved {0} to the Recycle Bin, {1}" : "Deleted {0}, {1}"), Label(done), Format.Bytes(done.Sum(item => item.Bytes)));
            var problems = new List<string>();
            if (permanent.Length > 0) problems.Add(string.Format(Words.Get("{0} deleted permanently"), permanent.Length.ToString("N0")));
            long stay = left.Length + parts.Sum(part => Math.Max(1, part.Was.FileCount - part.Files));
            if (stay > 0) problems.Add(string.Format(Words.Get(bin ? "{0} not moved" : "{0} not deleted"), stay.ToString("N0")));
            if (problems.Count > 0) outcome.Problem = string.Join(", ", problems);
            // of a folder, the files in it that could not go
            var why = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (path, reason) in went.Stayed) why[path] = reason;
            string Why(IPickedItem item) => CopyStatus.Sentence(why.TryGetValue(item.Path, out string reason) ? reason : went.Reason(item));
            var stayed = left.Concat(went.Stayed.Select(item => (IPickedItem)new CopyView.Item(item.Path, false, -1))).ToArray();
            if (stayed.Length > 0)
                outcome.Groups.Add(new Outcome.Group(notDone, went.StayedCount == 0 ? Label(left) : ToolList.Count(left.Length + went.StayedCount, "item", "items"), notDone, "IcAlert", "DangerText", true,
                    stayed, Why, Was, left.Length + went.StayedCount));
            if (some.Length > 0)
            {
                var amounts = some.ToDictionary(part => part.Was.Path, part => CopyStatus.Tally(part.Files, part.Was.FileCount, part.Bytes, part.Was.Bytes), StringComparer.Ordinal);
                outcome.Groups.Add(new Outcome.Group(Words.Get("Deleted in part"), Label(some.Select(part => part.Was).ToArray()), Words.Get("In part"), "IcAlert", "Warning", true,
                    some.Select(part => new CopyView.Item(part.Was.Path, true, part.Bytes)).ToArray(), item => amounts[item.Path], Was));
            }
            if (went.Gone.Length > 0)
                outcome.Groups.Add(new Outcome.Group(Words.Get("Not found"), Label(went.Gone), Words.Get("Gone"), "IcInfo", "Text2", false, went.Gone,
                    item => Words.Get("This item was moved, renamed or deleted after it was listed."), Was));
            if (permanent.Length > 0)
                outcome.Groups.Add(new Outcome.Group(Words.Get("Deleted permanently"), Label(permanent), Words.Get("Deleted permanently"), "IcTrash",
                    "DangerText", true, permanent, item => Words.Get("Windows could not keep it in the Recycle Bin and deleted it. This cannot be undone."), Was));
            if (done.Length > 0)
                outcome.Groups.Add(new Outcome.Group(Words.Get(bin ? "In the Recycle Bin" : "Deleted"), Label(done), Words.Get(bin ? "Recycled" : "Deleted"),
                    "IcCheck", "Success", false, done, null, Was));
            return outcome;
        }

        /// <summary>The result, in the place of the list; in a passing word while another page is open.</summary>
        /// <param name="parts">A folder went in part, so it is the files that count.</param>
        /// <param name="recycled">The run, where something of it is in the Recycle Bin now.</param>
        void Show(Outcome outcome, HashSet<string> left, bool parts = false, Went recycled = null)
        {
            Picked.ShowOutcome(outcome, left);
            _recycled = (recycled, left);
            EmptyBin.Visibility = recycled != null ? Visibility.Visible : Visibility.Collapsed;
            Retry.Visibility = Picked.Left != null ? Visibility.Visible : Visibility.Collapsed;
            // (of a folder only the files that are still there)
            var rest = _queue.Values.Where(item => item.IsFolder && left?.Contains(item.Path) == true).ToArray();
            string what = parts && rest.Length > 0 ? ToolList.Count(_queue.Values.Where(item => left.Contains(item.Path)).Sum(item => (long)item.FileCount), "file", "files") : Picked.Left;
            Retry.Content = string.Format(Words.Get(_noBin ? "Delete {0} permanently" : "Retry {0}"), what) + (_noBin ? "…" : "");
            Retry.ToolTip = Words.Get(_noBin ? "Skip the Recycle Bin. This cannot be undone." : "Review what is left once more and try it again.");
            UndoRun.Visibility = _undo.File != null ? Visibility.Visible : Visibility.Collapsed;
            UndoRun.Content = Words.Get("Undo");
            AsAdmin.Visibility = outcome.LacksRights ? Visibility.Visible : Visibility.Collapsed;
            UpdateBar();
            _main.RememberResult(this, outcome);
            outcome.Record("delete");
            if (_main.ViewHost.Content != this && !_main.IsClosed)
                _main.Toast(outcome.Problem == null ? outcome.Title : outcome.Title + ". " + outcome.Problem, Words.Get("Show"), () => _main.SelectTransfer(this), kind: outcome.Problem == null ? NoteKind.Done : NoteKind.Problem);
        }

        void ShowFreed()
        {
            var first = Picked.Outcome.Groups.SelectMany(group => group.Items).FirstOrDefault();
            var drive = first == null ? null : _drives.Of(first.Path);
            ToolList.ShowAfter(Now, drive, _undo.File != null, _forGood ? Words.Get("Cannot be undone") : null);
        }

        void Retry_Click(object sender, RoutedEventArgs e)
        {
            if (Picked.ChooseLeft() && Review.IsEnabled) Run(_noBin ? Method.Delete : Choice);
        }

        void AsAdmin_Click(object sender, RoutedEventArgs e) => QueueList.AskForRights(_main);

        internal Task FollowUndo(string file, IEnumerable<string> restored) =>
            string.Equals(_undo.File, file, StringComparison.OrdinalIgnoreCase)
                ? ToolList.ListAgain(_queue, _taken, restored, Picked, item => item.Key, path => path) : Task.CompletedTask;

        async void UndoRun_Click(object sender, RoutedEventArgs e)
        {
            UndoRun.IsEnabled = EmptyBin.IsEnabled = false;
            try
            {
                await UndoRuns.Recycled(_main, "delete", _undo.File, _undo.When, _undo.Title);
            }
            finally { UndoRun.IsEnabled = EmptyBin.IsEnabled = true; }
        }

        /// <summary>The question, the work and the progress are those of Cleanup.</summary>
        async void EmptyBin_Click(object sender, RoutedEventArgs e)
        {
            var shown = Picked.Outcome;
            var (went, left) = _recycled;
            bool? emptied;
            UndoRun.IsEnabled = EmptyBin.IsEnabled = false;
            try { emptied = await CleanupView.EmptyBin(_main, this, "delete", CleanupCatalog.RecycleBin()); }
            finally { UndoRun.IsEnabled = EmptyBin.IsEnabled = true; }
            if (_main.IsClosed) return;
            _drives.Forget();
            // (another run may have been started while this one waited its turn)
            if (emptied == true && went != null && Picked.Outcome == shown) ShowEmptied(went, left);
            else UpdateBar();
        }

        /// <summary>What the run moved to the bin is gone for good now, and cannot be undone any more.</summary>
        void ShowEmptied(Went went, HashSet<string> left)
        {
            went.Method = Method.Delete;
            (went.Done, went.Permanent) = (went.Done.Concat(went.Permanent).ToArray(), Array.Empty<Target>());
            _undo = default;
            _forGood = true;
            Picked.ShowOutcome(Result(went), left);
            _main.RememberResult(this, Picked.Outcome);
            EmptyBin.Visibility = UndoRun.Visibility = Visibility.Collapsed;
            UpdateBar();
        }

#if TESTS
        /// <summary>The page as it is once the bin was emptied: a check must not empty the real one.</summary>
        internal void ShowEmptiedForTest() => ShowEmptied(_recycled.Went, _recycled.Left);
#endif

        static string CountLabel(long count, string one, string many) => ToolList.Count(count, one, many);

        internal void DefaultAction(bool typing)
        {
            if (_adding || _stop != null) return;
            if (typing) Picked.LeaveBox(Review);
            else if (Picked.Outcome != null) Picked.FoldChosen();
            else if (Review.IsEnabled) Review_Click(null, null);
            else if (_queue.Count == 0) Add_Click(null, null);
        }
    }
}
