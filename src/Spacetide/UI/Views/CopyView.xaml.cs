using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>The Copy / Move page: the files and folders picked, where they go, and the run
    /// (<c>CopyView.Run.cs</c>).  The work itself is <see cref="CopyPlan"/> and <see cref="CopyRun"/>.</summary>
    internal partial class CopyView : UserControl, IActivatable, IDetachable, IPageBar, IPageMenu, IRefreshable, IHoldsWork
#if TESTS
        , IRenderPrep
#endif
    {
        /// <summary>A picked file or folder.  A file's size is read when it is added; a folder's comes from a scan
        /// that holds it, and is otherwise counted once the folder is listed.</summary>
        internal sealed class Item : IListedItem
        {
            internal int Node = -1;
            public string Path { get; }
            public string Name { get; }
            public bool IsFolder { get; }
            public long Bytes { get; }
            public long FileCount { get; }
            public long Modified { get; }
            public bool Gone { get; private set; }
            readonly long _folders;
            /// <summary>What is in a folder that was counted, for the picture; null where that is not known.</summary>
            internal Mix Mix { get; private set; }
            FileTree _mixed;
            int _version;

            /// <summary>The same from the open scan.</summary>
            internal Mix MixIn(FileTree tree, int folder)
            {
                if (_mixed == tree && _version == tree.Version) return Mix;
                (_mixed, _version) = (tree, tree.Version);
                return Mix = new Mix(tree, folder);
            }

            /// <summary>Holds what is in it, and no longer the scan it was counted with.</summary>
            internal void Forget() => _mixed = null;

            public string Contents => !IsFolder ? Words.Get("File") : FileCount < 0 ? Words.Get("Folder") : ToolList.Contents(FileCount, _folders);

            internal Item(string path, bool folder, long bytes, long files = -1, long folders = -1, long modified = 0)
            {
                Path = path;
                Name = path.Length <= 3 ? path : FileTree.NameIn(path);
                IsFolder = folder;
                Bytes = bytes;
                FileCount = folder ? files : 1;
                _folders = folders;
                Modified = modified;
            }

            public IListedItem AsGone()
            {
                var gone = (Item)MemberwiseClone();
                (gone.Node, gone.Gone) = (-1, true);
                return gone;
            }
        }

        readonly MainWindow _main;
        Dictionary<string, Item> _queue = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        CancellationTokenSource _stop;
        bool _adding;
        readonly CopyReadAhead _readAhead = new CopyReadAhead();
        readonly DriveRoom _drives = new DriveRoom();

        bool Moving => MoveMode.IsChecked == true;
        internal void Move(bool move) => (move ? MoveMode : CopyMode).IsChecked = true;
        CopyClash Clash => (CopyClash)ClashPicker.Choices.IndexOf(ClashPicker.Choices.First(c => c.IsChecked == true));

        internal CopyView(MainWindow main)
        {
            InitializeComponent();
            ToolList.NoSecondClick(After);
            UndoRun.ToolTip += " (Ctrl+Z)";
            Bar.Undo = () => UndoRun;
            Verify.IsChecked = Settings.Current.PasteVerify;
            _main = main;
            // the list is the one Delete has: what is picked is kept here, what is seen and done in it is there
            Picked.ResultActions(After);
            Picked.Init(this, "copy", _queue, queue => _queue = queue, () => !_adding && _stop == null);
            Picked.Filters.Sizes.ToolTip = Words.Get("Folders whose size is not known yet are left out. Choose Any size to see them.");
            Picked.CheckWith(Look, busy => { _adding = busy; UpdateBar(); }, this, known: FromScan, readFiles: ReadFiles, from: (item, tree, node) => Counted(tree, node, item.Path));
            Picked.AddRequested += () => Add_Click(null, null);
            Picked.PathsGiven += paths => { _ = AddPaths(paths); };
            Picked.OfferCleared(_main);
            Picked.Missing.InsideWanted += folder => { SearchLocation = folder; Add_Click(null, null); };
            Picked.OfferAction(Go, "IcCopy");
            Picked.Changed += UpdateBar;
            SizeChanged += (s, e) => FitStrip();
            SortOptions.FillMenu = entries => Entries(SortOptions, entries);
            Options.FillMenu = OptionsMenu;
            Verify.Checked += (s, e) => AutoVerify(true);
            Verify.Unchecked += (s, e) => AutoVerify(false);
            FastCopy.Checked += Dialogs.ConfirmBackgroundWrites;
            FastCopy.Checked += (s, e) => UpdateBar();
            FastCopy.Unchecked += (s, e) => UpdateBar();
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible)
                {
                    ShowAutoVerify();
                    OfferFastCopy(FastCopy);
                }
                UpdateBar();
            };
            foreach (var choice in ClashPicker.Choices) choice.Checked += (s, e) => UpdateBar();
            // the rule chosen for a copy or a plain move holds for one that is sorted into folders too, as far as that has it
            void Follow(Picker from, int one, Picker to, int other) => from.Choices[one].Click += (s, e) => to.Choices[other].IsChecked = true;
            Follow(ClashPicker, 0, MoveClash, 0);
            Follow(ClashPicker, 3, MoveClash, 1);
            Follow(MoveClash, 0, ClashPicker, 0);
            Follow(MoveClash, 1, ClashPicker, 3);
            foreach (var choice in SortInto.Choices) choice.Checked += (s, e) =>
            {
                if (SortBy == "none") InPlace.IsChecked = false;
                UpdateBar();
            };
            InPlace.Checked += (s, e) =>
            {
                if (SortBy == "none") SortInto.Choices[1].IsChecked = true;
                UpdateBar();
            };
            InPlace.Unchecked += (s, e) => UpdateBar();
            KeepFolders.Checked += (s, e) => UpdateBar();
            KeepFolders.Unchecked += (s, e) => UpdateBar();
            Pattern.TextChanged += (s, e) => UpdateBar();
            CopyMode.Checked += (s, e) => UpdateBar();
            MoveMode.Checked += (s, e) => UpdateBar();
            To.TextChanged += (s, e) => UpdateBar();
            To.LostKeyboardFocus += (s, e) => ShowEnd();
            FolderBox.TakesPaths(To);
            // (a folder over the pane "Destination" too; anything else goes on the list, as everywhere on the page)
            Panes.Side.AllowDrop = true;
            Panes.Side.DragOver += (s, e) => { if (TakesAsDestination(e)) FolderBox.Say(e); };
            Panes.Side.Drop += (s, e) =>
            {
                if (!TakesAsDestination(e)) return;
                e.Handled = true;
                FolderBox.Fill(To, DropPointer.Paths(e.Data)[0]);
            };
            Figures.Children.Add(_amount);
            Figures.Children.Add(_free);
            Figures.Children.Add(_time);
            Panes.SideChanged += PictureLater;
            Route.Picked += box =>
            {
                // (while no place is chosen the picture offers the drives)
                if (box.More != null) ShowMore(box.More);
                else if (box.Used >= 0) To.Text = box.Path;
                else Picked.Choose(box.Path);
            };
            Route.SizeChanged += (s, e) => PlaceFolders();
            Steps.Page = this;
            Steps.Chosen += folder => To.Text = folder;
            Steps.NewWanted += folder =>
            {
                // (it is made when the copy starts: here it only gets its name)
                string name = Words.Get("New folder");
                To.Text = FileTree.Join(folder, name);
                To.Focus();
                To.Select(To.Text.Length - name.Length, name.Length);
            };
            Route.MenuWanted += box => { if (box.Used < 0 && box.More == null) Picked.OpenMenu(box.Path); };
            _drives.Known += PictureLater;
            Picked.Refresh();
        }

        internal void ExclusionsChanged() => ListAgain(choice: true);

        /// <param name="choice">What is chosen in the list stays so: without it the button would take the whole list.</param>
        void ListAgain(bool choice)
        {
            if (_stop != null || _adding) return;   // (done after that)
            if (Picked.Scanned is ScanFiles files)
            {
                files.ExcludeIgnored();
                if (files.Empty) Picked.Scanned = null;
            }
            if (choice) Picked.Relist();
            else Picked.Refresh();
        }

        public PageBar Bar => Picked.Bar;

        public void FillMenu(PageMenu menu)
        {
            if (Panes.SideUseful)
            {
                Panes.Offer(menu);
                menu.Line();
            }
            Picked.FillMenu(menu, _main);
            menu.Add(Words.Get("Move and sort files…"), () => _main.SortFolder(null), "IcFolderOpen");
            menu.Line();
            menu.Add(Words.Get("Copy / Move settings…"), () => _main.OpenSettings("transfers"), "IcCog");
        }

        void RequiredVerify_Click(object sender, RoutedEventArgs e) => _main.OpenSettings("transfers");

        void CloseRoute_Click(object sender, RoutedEventArgs e) => Panes.SideOpen = false;

        public void Activated()
        {
            _drives.Forget();
            _runs = null;
            Picked.Activated();
            PictureLater();
        }

        public bool HoldsWork => !EmptyList || Picked.Outcome != null;

        public void Detach()
        {
            _readAhead.Stop();
            _stop?.Cancel();
            Picked.StopCheck();
        }

#if TESTS
        internal bool Running => ListBusy;
        // (the checks look at the list through the page)
        internal RangeList Files => Picked.Files;
        internal IEnumerable<Item> Listed => Files.Items.Cast<QueueRow>().Select(row => (Item)row.Item);
        internal Button ClearList => Picked.ClearList;
        internal TextBlock Status => Picked.Status;
        internal NoMatches Empty => Picked.Empty;
        internal StackPanel EmptyPreview => Picked.EmptyPreview;
        internal QueueFilters QueueTools => Picked.Filters;

        /// <summary>The page with something in its list, for a picture: "preview", or one of its states.</summary>
        public void PrepareForRender(string action)
        {
            if (action?.StartsWith("real:") == true) { TakeForFilm(action.Substring(5)); return; }
            var tree = AppState.I.Tree;
            if (tree == null || action is not ("preview" or "chosen" or "nowhere" or "full" or "same-drive" or "sort-preview" or "sort-year" or "in-place" or "review" or "review-here" or "done" or "stopped" or "left-out" or "many" or "closed" or "unknown" or "inside")) return;
            var files = Enumerable.Range(1, tree.Count - 1).Where(n => tree.IsAlive(n) && !tree.IsDir(n)).OrderByDescending(n => tree.Size[n]).ToList();
            if (action is "sort-preview" or "sort-year" or "in-place" or "review" or "review-here")
            {
                OpenMove(tree, files.Where(n => FileTypes.Of(tree, n) is FileCategory.Video or FileCategory.Images).Take(400).ToList());
                SortInto.Choices[action == "sort-year" ? 2 : action is "in-place" or "review-here" ? 1 : 4].IsChecked = true;
                InPlace.IsChecked = action is "in-place" or "review-here";
            }
            else if (action == "unknown")
            {
                // (folders no scan holds, on a drive that does not say how much is in them)
                foreach (string path in new[] { @"D:\Photos\2024", @"D:\Photos\2025", @"D:\Recordings" }) Add(new Item(path, true, -1));
                Picked.Refresh();
                Picked.StopCheck();
            }
            else
            {
                var folders = Enumerable.Range(1, tree.Count - 1).Where(n => tree.IsAlive(n) && tree.IsDir(n) && tree.Files[n] is > 40 and < 20000 && tree.Size[n] is > 2L << 30 and < 14L << 30)
                    .OrderByDescending(n => tree.Size[n]).Where((n, i) => i % 5 == 2).Take(4);
                foreach (int n in folders.Concat(files.Where((n, i) => i % 40 == 9).Take(3))) Add(Scanned(tree, n, tree.GetPath(n)));
                Picked.Refresh();
            }
            if (action != "nowhere") To.Text = action == "same-drive" ? @"C:\Archive" : @"E:\Backup";
            if (action is "same-drive" or "stopped" or "inside") MoveMode.IsChecked = true;
            if (action == "inside") To.Text = _queue.Values.First(item => item.IsFolder).Path + @"\Old";
            if (action == "full") foreach (var drive in HomeView.FakeDrives.Where(drive => drive.Letter == 'E')) drive.FreeBytes = 9L << 30;
            FolderSteps.Sample = path => path == @"E:\" ? new[] { "Backup", "Media", "System images", "Virtual machines" } : path == @"E:\Backup" ? new[] { "2024", "2025", "2026", "Documents", "Games",
                "Phone", "Photos", "Projects", "Recordings", "Website" } : null;
            _sampleRuns = new List<CopyHistory.Entry> { new CopyHistory.Entry { Bytes = 34L << 30, Took = TimeSpan.FromSeconds(252), Target = @"E:\Backup" } };
            if (action == "closed") Panes.SideOpen = false;
            if (action == "chosen") Files.Pick(Enumerable.Range(0, Files.Items.Count).Where(i => i % 3 == 0));
            if (action is "review" or "review-here")
            {
                // (made-up answers of a disk: every ninth name is taken, a few files may not be moved)
                var sources = Picked.BatchNumbers.Select(i => Source.FromNode(tree, ((ScanFiles)Picked.Scanned).Node(i))).ToList();
                var world = new Organizer.World
                {
                    Exists = path => path.Length % 9 == 0 && !path.EndsWith(").mp4") && !path.EndsWith(").jpg"),
                    Protected = path => path.Length % 31 == 0 ? "Windows needs this file." : null
                };
                var rule = new MoveRule { Destination = Here ? "" : To.Text, Subfolders = MoveRule.Pattern(SortBy, Pattern.Text) };
                Asked(Organizer.Move(sources, rule, ClashMode.AddNumber, world, 0, sources.Count, null, Words.Get), sources.Count, sources.Count, rule,
                    ClashMode.AddNumber, TimeSpan.FromMilliseconds(212));
            }
            if (action == "many") _main.ManyTransfers(this);
            if (action == "left-out")
                Picked.ShowLeftOut(new List<(string, bool, string)> { (@"D:\Old\Letters.docx", false, CopyStatus.Sentence("This file or folder does not exist.")) }, 1, false, _main);
            Picked.DrawMenu(this);
            if (action is not ("done" or "stopped")) return;
            var batch = _queue.Values.OrderByDescending(item => item.Bytes).ToArray();
            var plan = new CopyPlan { Target = @"E:\Backup" };
            var result = new CopyResult { Files = batch.Sum(item => item.FileCount) - 1, Bytes = batch.Sum(item => item.Bytes), Failed = 1, ErrorCount = 1 };
            result.Errors.Add(batch[1].Path + "\\Archive.pst\n" + ShellRecycle.InUse);
            if (action == "stopped")
            {   // (a move whose drive did not answer any more)
                result = new CopyResult { Move = true, Stopped = true, NoAnswer = true, Files = 1204, Removed = 1192, Bytes = 9L << 30, Kept = 12, KeptByStop = 12, ErrorCount = 12 };
                for (int i = 1; i <= 12; i++) result.Errors.Add(batch[0].Path + $"\\IMG_{i:0000}.jpg\nThis file was copied, but the original was kept: the move was stopped before it could be compared again.");
            }
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var ways = batch.Select((item, k) => k == 1 || result.Stopped ? Went.InPart : Went.All).ToArray();
                var outcome = Result(result, plan, batch, TimeSpan.FromSeconds(258), ways);
                LeaveList(batch.Where((item, k) => ways[k] == Went.All));
                Show(outcome, @"E:\Backup", null);
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        static List<CopyHistory.Entry> _sampleRuns;
        internal List<CopyHistory.Entry> RunsForTest { set => _runs = value; }
        internal string ExpectedForTest => _time.IsVisible ? _time.Value + ", " + _time.Note : "";

        /// <summary>For a picture: as if it ran, or waited for its turn.</summary>
        internal void Pretend(string target, bool queued)
        {
            foreach (var path in new[] { @"D:\Photos\2023", @"D:\Photos\2024", @"D:\Videos\Lisbon, full cut.mov" })
                Add(new Item(path, path[path.Length - 4] != '.', 12L << 30, 340));
            Picked.Refresh();
            To.Text = target;
            _stop = new System.Threading.CancellationTokenSource();
            Queued = queued;
        }
#endif

        // Auto verify, here as in Settings and in the copy window of File Explorer: one setting, kept for the next copies.
        void AutoVerify(bool on)
        {
            if (Settings.Current.PasteVerify != on)
            {
                Settings.Current.PasteVerify = on;
                Settings.Current.Save();
            }
            UpdateBar();
        }

        internal void ShowAutoVerify() => Verify.IsChecked = Settings.Current.PasteVerify;

        string SortBy => (string)SortInto.Choices.First(c => c.IsChecked == true).Tag;
        string _missing;
        bool Here => Moving && InPlace.IsChecked == true;
        bool ReviewMove => Moving && (Picked.Scanned != null || SortBy != "none" || KeepFolders.IsChecked == true);

        void UpdateBar()
        {
            if (_main == null || _stop != null) return;
            int count = Picked.BatchCount;
            bool move = Moving;
            if (IsVisible && !_adding && !move && (Verify.IsChecked == true || FastCopy.IsChecked != true) && Picked.Scanned == null &&
                count > 0 && count <= CopyReadAhead.MaxFiles)
                _readAhead.Schedule(Picked.Batch<Item>().Where(i => !i.IsFolder && i.Bytes >= CopyRun.LargeFrom).Select(i => i.Path).ToArray(), To.Text);
            else _readAhead.Stop();
            Verify.Visibility = move ? Visibility.Collapsed : Visibility.Visible;
            RequiredVerify.Visibility = move ? Visibility.Visible : Visibility.Collapsed;
            bool review = ReviewMove;
            if (move)
            {
                bool verifyMove = review || Settings.Current.VerifyMoves;
                bool earlyMove = !verifyMove && Settings.Current.SkipMoveFlush;
                RequiredVerify.Content = Words.Get(verifyMove ? "Every move is verified" : earlyMove ? "Moves finish without any check" : "Moves are not verified");
                RequiredVerify.ToolTip = Words.Get(review ? "Moves with a sorting preview keep their own safety checks." :
                    verifyMove ? "Change move verification in Settings under Copy / Move." :
                    earlyMove ? Settings.MoveFlushWarning : Settings.MoveVerificationWarning);
            }
            InPlace.Visibility = SortBy == "none" ? Visibility.Collapsed : Visibility.Visible;   // (it says where the sorted files go)
            To.IsEnabled = ToLabel.IsEnabled = Browse.IsEnabled = KeepFolders.IsEnabled = !Here;
            (review ? ClashPicker : MoveClash).Visibility = Visibility.Collapsed;
            string destination = Here ? "" : To.Text.Trim().Trim('"');
            _missing = Wsl.ReadOnly(destination) ? Words.Get(Wsl.ReadOnlyNote) :
                ServerFolder.IsAddress(destination) ? Words.Get(ServerFolder.FileManagerOnly) :
                !Here && destination.Length == 0 ? Words.Get("Choose a destination.") :
                move && SortBy == "custom" && string.IsNullOrWhiteSpace(Pattern.Text) ? Words.Get("Enter a subfolder pattern.") : null;
            Go.Content = review ? Words.Get("Review move…") : count == 0 ? Words.Get(move ? "Move" : "Copy") :
                string.Format(Words.Get(move ? "Move {0}" : "Copy {0}"), Picked.BatchLabel);
            Ready();
            FitStrip();
            bool done = Picked.Outcome != null;
            Panes.SideUseful = !done;   // give results the full width without changing the saved split
            if (!done)
            {
                (_rest, _taken) = (null, null);
                Picked.Say(review && Picked.BatchFolders > 0 ? Words.Get("The files in the listed folders move. The folders themselves stay.") : null);
            }
            Before.Visibility = done ? Visibility.Collapsed : Visibility.Visible;
            After.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
            PictureLater();
            if (!IsVisible) return;
            _main.UpdateNavigation();   // (Refresh waits while items are added)
            if (JobNumber != 0) _main.UpdateTransferBar();
        }

        void Ready()
        {
            if (_stop != null) return;   // (the button is Stop meanwhile)
            Go.IsEnabled = Picked.BatchCount > 0 && _missing == null && _cannot == null && !_adding && !_permitting;
            Go.ToolTip = _adding ? Words.Get("Adding items…") : _missing ?? _cannot ?? Words.Get("Start (Enter).");
        }

        Picker ClashNow => ReviewMove ? MoveClash : ClashPicker;

        // The destination has the room the others leave.  Where there is too little, they go behind the menu of options one after
        // the other: the checks first, then the folders, what happens to a file that is already there, and at last how files are
        // sorted, which decides what the button does.
        void FitStrip()
        {
            Pattern.Width = ActualWidth >= 1250 ? 160 : 120;
            if (ActualWidth == 0) return;
            bool move = Moving;
            double Wide(UIElement part, bool shown = true)
            {
                part.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
                part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return part.DesiredSize.Width;
            }
            const double least = 130, most = 520;
            // Measure the translated hint and the options button. A long path still scrolls within its box.
            To.Width = To.Text.Length == 0 ? double.NaN : least;
            double room = ActualWidth - Strip.Padding.Left - Strip.Padding.Right - Wide(Go) - Wide(Where) - Wide(Pattern, move && SortBy == "custom") - (Space.Text.Length > 0 ? Math.Min(420, Wide(Space)) : 0);
            double want = Math.Max(least, Math.Ceiling(To.DesiredSize.Width)), see = Wide(SeeDrive, _full != null);
            room -= see;
            room += To.DesiredSize.Width - want - 14;   // same gap before the action as between the other groups
            double sort = Wide(SortInto, move), clash = Wide(ClashNow), folders = Wide(SortOptions, move), checks = Options.Whole;
            Options.Folded = sort + clash + folders + checks > room;
            if (Options.Folded)
            {
                checks = Wide(Options);
                if (sort + clash + folders + checks > room) folders = Wide(SortOptions, false);
                if (sort + clash + checks > room) clash = Wide(ClashNow, false);
                if (sort + checks > room) sort = Wide(SortInto, false);
                if (checks > room && see > 0)
                {
                    Wide(SeeDrive, false);
                    room += see;
                }
            }
            To.Width = Math.Max(least, Math.Min(most, Math.Floor(want + room - sort - clash - folders - checks)));
            ShowEnd();
        }

        /// <summary>A path longer than its box shows where it ends, unless it is being typed; all of it is in the tip.</summary>
        void ShowEnd()
        {
            string tip = Words.Get("The folder the items go into. SpaceTide creates it if it does not exist.");
            To.ToolTip = To.Text.Length > 14 ? To.Text.Trim() + "\n" + tip : tip;
            Dispatcher.BeginInvoke(new Action(() => { if (!To.IsKeyboardFocusWithin) To.ScrollToHorizontalOffset(double.MaxValue); }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // The same choices in a menu, for a window too narrow to have them side by side.
        void OptionsMenu(ItemCollection entries)
        {
            if (Moving && SortInto.Visibility != Visibility.Visible) entries.Add(SortInto.AsMenu());
            if (ClashNow.Visibility != Visibility.Visible) entries.Add(ClashNow.AsMenu());
            if (Moving && SortOptions.Visibility != Visibility.Visible)
            {
                Entries(SortOptions, entries);
                entries.Add(new Separator());
            }
            Entries(Options, entries);
        }

        static void Entries(OverflowGroup group, ItemCollection entries)
        {
            var menu = new PageMenu(entries);
            foreach (FrameworkElement choice in group.Items)
            {
                if (choice.Visibility != Visibility.Visible) continue;
                if (choice is Picker picker) entries.Add(picker.AsMenu());
                else if (choice is Button button) menu.Add((string)button.Content, () => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), tip: button.ToolTip as string);
                else if (choice is CheckBox box)
                {
                    // A choice can hide Fast copy, disable Keep folder structure or change the conflict choices.
                    // Close the menu on selection so the next choice always sees the current options.
                    MenuItem entry = null;
                    entry = menu.Add((string)box.Content, () =>
                    {
                        if (ItemsControl.ItemsControlFromItemContainer(entry) is ContextMenu owner) owner.IsOpen = false;
                        box.IsChecked = box.IsChecked != true;
                    },
                        on: box.IsChecked == true, tip: box.ToolTip as string, enabled: box.IsEnabled);
                }
            }
        }

        /// <summary>One folder that is not dragged from the list itself.</summary>
        bool TakesAsDestination(DragEventArgs e) => To.IsEnabled && _stop == null && !_adding && FileDrag.From?.IsDescendantOf(Picked) != true && FolderBox.IsFolder(e.Data);

        void Browse_Click(object sender, RoutedEventArgs e)
        {
            string folder = FolderPicker.Pick(_main, Words.Get("Choose where the items go"), To.Text);
            if (folder != null) To.Text = folder;
        }

        internal void DefaultAction(bool typing)
        {
            if (_adding || _stop != null) return;
            if (typing) Picked.LeaveBox(Go);
            else if (Picked.Outcome != null) Picked.FoldChosen();
            else if (Go.IsEnabled && Go.IsVisible) Go_Click(null, null);
            else if (Picked.Total == 0) Add_Click(null, null);
        }

        // ------------------------------------------------------------------ adding

        internal string SearchLocation { get; private set; }

        async void Add_Click(object sender, RoutedEventArgs e)
        {
            if (_adding || _stop != null) return;
            var choice = ScanSetDialog.AddItems(_main, SearchLocation, _queue.Keys, deleting: false, copying: true, moving: Moving);
            if (!choice.Show()) return;
            var added = choice.Search.Result;
            if (choice.Search.Source.Length > 0) SearchLocation = choice.Search.Source;
            // what a scan holds brings its size and counts along; any other path is looked at on the disk
            await AddAll(added.Scanned.Where(part => part.Tree.Version == part.Version).Select(part => (part.Tree, (IList<int>)part.Nodes)).ToList(), added.Items, added.Details);
        }

        /// <summary>What Explore or Search has selected.</summary>
        internal void AddSelection(FileTree tree, IEnumerable<int> nodes) =>
            _ = AddAll(new List<(FileTree, IList<int>)> { (tree, nodes as IList<int> ?? nodes.ToList()) }, Array.Empty<string>());

        /// <summary>Files and folders by path: dropped, pasted or browsed to.  A folder a scan holds gets its size
        /// from there; any other is counted once it is listed.</summary>
        internal Task AddPaths(string[] paths) => AddAll(new List<(FileTree, IList<int>)>(), paths);

        async Task AddAll(List<(FileTree Tree, IList<int> Nodes)> picks, string[] paths, (long Size, long Modified)[] details = null)
        {
            if (Busy()) return;
            _adding = true;
            UpdateBar();
            var (watch, rules) = (System.Diagnostics.Stopwatch.StartNew(), IgnoredPaths.Current);
            List<Item> made;
            int firstNew;
            var found = new Looked();
            try
            {
                // (each frees the window's thread only where that is worth it: what a scan knows of a few items is there at once)
                int count = picks.Sum(part => part.Nodes.Count);
                using var loading = Loading.Begin(this, Words.Get("Checking items to add"), delayBar: true);
                List<string> unnamed = null;
                if (count < QueueList.Many) made = FromScans(picks, out unnamed);
                else made = await Task.Run(() => FromScans(picks, out unnamed));
                if (unnamed != null) paths = paths.Concat(unnamed).ToArray();
                if (paths.Length > 0) found = await Task.Run(() => LookAt(paths, details));
                if (_main.IsClosed) return;
                for (int i = 0; i < found.Items.Count; i++)
                {
                    var item = found.Items[i];
                    if (item.IsFolder) found.Items[i] = FromScan(item) ?? item;
                }
                if (made.Count == 0) made = found.Items;
                else made.AddRange(found.Items);
                if (paths.Length > 0)
                    if (found.Left > 0) Picked.ShowLeftOut(found.Missing, found.Left, found.Denied, _main);
                    else Picked.Missing.Visibility = Visibility.Collapsed;
                firstNew = await Picked.Grow(made, () => { foreach (var item in made) Add(item); }, watch);
            }
            finally { FinishAdding(rules); }
            Picked.KeysToNew(firstNew);
        }

        void FinishAdding(IgnoredPaths rules)
        {
            _adding = false;
            if (rules != IgnoredPaths.Current && !_main.IsClosed) ExclusionsChanged();
            UpdateBar();
            _main.UpdateNavigation();   // (Refresh waited for it)
        }

        /// <param name="unnamed">Names Windows cannot open (Linux wrote them) go the way of the paths, which says what was not added and why.</param>
        static List<Item> FromScans(List<(FileTree Tree, IList<int> Nodes)> picks, out List<string> unnamed)
        {
            var made = new List<Item>(picks.Count == 1 ? picks[0].Nodes.Count : 0);
            unnamed = null;
            foreach (var (tree, nodes) in picks)
            {
                var items = new Item[nodes.Count];
                void Make(int k)
                {
                    int n = nodes[k];
                    if ((uint)n < (uint)tree.Count && tree.IsAlive(n)) items[k] = Scanned(tree, n, tree.GetPath(n));
                }
                if (items.Length < QueueList.Many) for (int k = 0; k < items.Length; k++) Make(k);
                else Parallel.For(0, items.Length, Make);
                foreach (var item in items)
                    if (item == null) continue;
                    else if (Organizer.CannotBeOpened(item.Path)) (unnamed ??= new List<string>()).Add(item.Path);
                    else made.Add(item);
            }
            return made;
        }

        /// <summary>A listed folder with its size and counts, from the scan that holds it; null where none does.</summary>
        static Item FromScan(IPickedItem folder)
        {
            var tree = ToolFileSource.FindIndexed(folder.Path, null, out int[] roots);
            return tree != null && roots.Length == 1 && string.Equals(tree.GetPath(roots[0]), folder.Path, StringComparison.OrdinalIgnoreCase)
                ? Scanned(tree, roots[0], folder.Path) : null;
        }

        /// <summary>What there is at the paths given, and what could not be looked at.</summary>
        sealed class Looked
        {
            internal readonly List<Item> Items = new List<Item>();
            internal readonly List<(string Path, bool Folder, string Why)> Missing = new List<(string, bool, string)>();
            internal int Left;
            internal bool Denied;
        }

        static Looked LookAt(string[] paths, (long Size, long Modified)[] details)
        {
            var found = new Looked();
            found.Items.Capacity = paths.Length;
            // A bounded folder listing supplies the size and date of ordinary files.
            // Keep the separate lookup for links, folders, unusual paths and misses.
            bool checkedAtAdd = details != null;
            if (!checkedAtAdd && paths.Length >= ReadTogether) details = ReadDetails(paths, default);
            var seen = new HashSet<string>(paths.Length, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < paths.Length; i++)
            {
                string given = paths[i];
                if (!seen.Add(given)) continue;
                try
                {
                    bool listed = details != null && i < details.Length && details[i].Modified > 0;
                    string path = checkedAtAdd && listed ? given : CopyPlan.Full(given);
                    if (listed && path == given)
                    {
                        found.Items.Add(new Item(path, false, details[i].Size, modified: details[i].Modified));
                        continue;
                    }
                    if (!WslSessions.CanRead(path)) throw new FileNotFoundException(Actions.NotFound(path));
                    var info = new FileInfo(Organizer.Long(path));
                    // (a link to a folder goes as the one item it is, as from Windows' own copy)
                    if ((int)info.Attributes == -1) throw new FileNotFoundException(Actions.NotFound(path));
                    bool directory = (info.Attributes & FileAttributes.Directory) != 0;
                    found.Items.Add(new Item(path, directory && (info.Attributes & FileAttributes.ReparsePoint) == 0, directory ? -1 : info.Length, modified: info.LastWriteTimeUtc.ToFileTimeUtc()));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
                {
                    found.Left++;
                    found.Denied |= Elevation.Lacks(ex);
                    if (found.Missing.Count < 100) found.Missing.Add((given, false, CopyStatus.Sentence(ex.Message)));
                }
            }
            return found;
        }

        const int ReadTogether = 256;

        static (long Size, long Modified)[] ReadDetails(string[] paths, CancellationToken stop)
        {
            var details = new (long Size, long Modified)[paths.Length];
            RenameList.DroppedFiles(paths, stop, namesOnly: true, details: details);
            return details;
        }

        // Refresh uses a fresh listing, never the one that added the files. The
        // ordinary lookup below still handles folders, links and any misses.
        static void ReadFiles(PickedItems items, IPickedItem[] now, CancellationToken stop)
        {
            if (items.Count < ReadTogether) return;
            var paths = new string[items.Count];
            for (int i = 0; i < paths.Length; i++)
            {
                if ((i & 4095) == 0) stop.ThrowIfCancellationRequested();
                paths[i] = items.Path(i);
            }
            var details = ReadDetails(paths, stop);
            for (int i = 0; i < paths.Length; i++)
                if (details[i].Modified > 0)
                    now[i] = new Item(paths[i], false, details[i].Size, modified: details[i].Modified);
        }

        // A listed item as the disk has it now: a file's size and date, a folder with everything in it.
        static IPickedItem Look(IPickedItem item, ScanProgress progress, CancellationToken stop)
        {
            if (!WslSessions.CanRead(item.Path, existingOnly: true)) throw new FileNotFoundException();
            var info = new FileInfo(Organizer.Long(item.Path));
            if ((int)info.Attributes == -1) throw new FileNotFoundException();
            bool directory = (info.Attributes & FileAttributes.Directory) != 0, folder = directory && (info.Attributes & FileAttributes.ReparsePoint) == 0;
            if (!folder) return new Item(item.Path, false, directory ? -1 : info.Length, modified: info.LastWriteTimeUtc.ToFileTimeUtc());
            var tree = ScanEngine.Scan(new ScanOptions { Path = item.Path, KeepRefreshState = false, Metric = SizeMetric.Logical }, progress, stop);
            return Counted(tree, tree.Root, item.Path);
        }

        // A folder with what is in it, without holding on to the scan that says so.
        static Item Counted(FileTree tree, int n, string path)
        {
            var counted = Scanned(tree, n, path);
            counted.MixIn(tree, n);
            counted.Forget();
            return counted;
        }

        public bool CanRefresh => Picked.CanCheck;
        public string RefreshTip => Picked.CheckTip;
        public void Refresh() => Picked.Check(_main);

        static Item Scanned(FileTree tree, int n, string path) =>
            tree.IsDir(n) ? new Item(path, true, tree.Size[n], tree.Files[n], tree.Dirs[n], tree.Modified[n]) : new Item(path, false, tree.Size[n], modified: tree.Modified[n]);

        void Add(Item item)
        {
            if (string.IsNullOrEmpty(item.Path)) return;
            if (Picked.Scanned is ScanFiles files && files.ContainsPath(item.Path)) return;
            _queue[item.Path] = item;
        }

        internal bool OnKey(Key key, ModifierKeys mods, bool typing) => Picked.OnKey(key, mods, typing);
    }
}
