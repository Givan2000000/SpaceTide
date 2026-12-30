using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// Commander: any number of panels, each a plain list of a folder with tabs of its own, placed as one likes; what is picked in one is
    /// copied or moved into another.  The files go the way they go everywhere in SpaceTide.  Only the folders on show are read and watched.
    /// </summary>
    internal partial class CommanderView : UserControl, IActivatable, IDetachable, IRefreshable, IThemeAware, IPageBar, IPageMenu, IBrowses
#if TESTS
        , IRenderPrep
#endif
    {
        const string Page = "commander";
        readonly MainWindow _main;
        readonly DispatcherTimer _saves = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        readonly OneLine _head = new OneLine();
        readonly Button _layoutMenu, _swap, _same, _compare, _details, _exportAll, _selection;
        FilePanel[] _shown = Array.Empty<FilePanel>();   // from the top left on
        FilePanel _active, _before;
        readonly string _swapTip, _sameTip, _compareTip;
        FileLook _look;

        public PageBar Bar { get; } = new PageBar();

        internal CommanderView(MainWindow main)
        {
            _main = main;
            InitializeComponent();
            Button Head(string text, string icon, string style, string tip)
            {
                var button = new Button { Content = text, Style = V.StyleOf(style), Margin = V.Space(right: 8), ToolTip = tip };
                button.SetResourceReference(TagProperty, icon);
                _head.Children.Add(button);
                return button;
            }
            Head(Words.Get("Add panel"), "IcPlus", "StripAction", Words.Keyed(Words.Get("Opens one more panel (Ctrl+N)."))).Click += (s, e) => AddPanel(_active);
            _layoutMenu = Head(Words.Get("Layout"), "IcColumns", "HeadMenu", Words.Get("Choose how many panels are open, and where"));
            _swap = Head(Words.Get("Swap"), "IcSwap", "StripAction", Words.Keyed(Words.Get("The two panels change places (Ctrl+U).")));
            _same = Head(Words.Get("Same folder"), "IcFolderOpen", "StripAction", Words.Keyed(Words.Get("Open this folder in the other panel too (Ctrl+Right).")));
            _compare = Head(Words.Get("Compare"), "IcFiles", "HeadMenu", Words.Get("Shows where this folder and the one in the other panel differ."));
            (_swapTip, _sameTip, _compareTip) = ((string)_swap.ToolTip, (string)_same.ToolTip, (string)_compare.ToolTip);
            _details = Head(Words.Get("Preview"), "IcEye", "StripAction", Words.Get("Shows a preview and the details of the selected file."));
            _exportAll = Head(Words.Get("Export all…"), "IcDownload", "StripAction", Words.Get("Export all panels to CSV"));
            _exportAll.Click += (s, e) => SavePanels();
            OneLine.SetDrop(_exportAll, 1);
            _selection = Head(null, "IcClose", "StripButton", Words.Get("Select none") + " (Esc)");
            _selection.Visibility = Visibility.Collapsed;
            _selection.Focusable = false;
            _selection.Click += (s, e) => Unmark();
            OneLine.SetDrop(_selection, 5);
            OneLine.SetDrop(_details, 1);
            OneLine.SetDrop(_compare, 2);
            OneLine.SetDrop(_same, 3);
            OneLine.SetDrop(_swap, 4);
            _details.Click += (s, e) => Looks.SideOpen = !Looks.SideOpen;
            _swap.Click += (s, e) => Swap();
            _same.Click += (s, e) => SameFolder();
            ButtonMenu.Under(_layoutMenu, LayoutMenu);
            ButtonMenu.Under(_compare, CompareMenu);
            ButtonMenu.Under(NewFolder, NewMenu);
            Bar.Start = _head;
            _main.PreviewKeyDown += PanelKeys;
            _main.PreviewKeyUp += PanelKeys;
            _main.Deactivated += LostKeys;
            _main.Activated += BackToWindow;

            _saves.Tick += (s, e) => Remember();
            Pinned.Chosen += (path, behind) => { if (behind) _active.Add(path, go: false); else Open(path); };
            Pinned.MenuOf = path => OfBranch(_active, path);
            Room.Resized += Changed;
            ShowDetails();
            if (App.OneMore != null) Restore("1", FilePanel.KeptOf(App.OneMore), 0);
            else Restore(Settings.Current.CommanderLayout, Settings.Current.CommanderTabs, Settings.Current.CommanderActive);
            MainWindow.OnResetLayouts(this, () =>
            {
                if (_shown.Length > 0) Lay(PanelRoom.Even(Room.Layout));
                ShowDetails();
                Pinned.Show(true);
            });
            Looks.SideChanged += () =>
            {
                if (Settings.Current.CommanderDetails != Looks.SideOpen)
                {
                    Settings.Current.CommanderDetails = Looks.SideOpen;
                    Settings.Current.Save();
                }
                ShowLook();
            };
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible)
                {
                    _shownWith = Chosen;
                    _ctrl = false;
                    Unmark();
                }
                else
                {
                    if (_shownWith != Chosen) ChoicesChanged();
                    _look?.RefreshMapLook();
                    _large?.RefreshMapLook();
                    RefreshLinux();
                }
                ShowSelection();
                Live();
            };
            AppState.I.FilesChanged += Told;
            AppState.I.TreeChanged += Scanned;
            Pins.Changed += PinsChanged;
            Labels.Changed += LabelsChanged;
        }

        // ------------------------------------------------------------------ the page comes and goes

        // One asynchronous read for all panels. A WSL shortcut is never a drive
        // in a This PC search, scan, selection or transfer.
        int _askedLinux;
        WslMount[] _linux = Array.Empty<WslMount>();

        void BackToWindow(object sender, EventArgs e)
        {
            if (IsVisible) RefreshLinux();
        }

        internal async void RefreshLinux()
        {
            int asked = ++_askedLinux;
            var places = await Places.LinuxPlaces();
            if (asked == _askedLinux && IsVisible) ShowLinux(places);
        }

        internal void ShowLinux(List<WslMount> places)
        {
            ++_askedLinux;
            var shown = places.Where(m => !IgnoredPaths.Current.Hides(m.Path)).ToArray();
            if (_linux.Select(m => m.Path).SequenceEqual(shown.Select(m => m.Path))) return;
            _linux = shown;
            foreach (var panel in _shown) panel.ShowLinux(_linux);
        }

        void Live()
        {
            foreach (var panel in _shown) panel.Live(IsVisible);
            if (IsVisible) _main.OfferScanOf(_active.Folder);
            if (!IsVisible) LetGo();
            if (!IsVisible && _saves.IsEnabled) Remember();
        }

        // What Settings can change while another page is on show.
        static (bool, bool, bool, bool, bool, bool, bool) Chosen => Settings.Current is var s ? (s.CommanderHidden, s.CommanderFoldersOnly, s.CommanderInks, s.CommanderBars, s.CommanderCounts, s.CommanderDetails, s.CommanderDetailsOff) : default;
        (bool, bool, bool, bool, bool, bool, bool) _shownWith = Chosen;

        void ChoicesChanged()
        {
            foreach (var panel in _shown) panel.Relist();     // (the rest they look at when they come back: Live)
            ShowDetails();
        }

        internal void ShowDetails()
        {
            Looks.SideOpen = Settings.Current.CommanderDetails;
            Looks.SideUseful = !Settings.Current.CommanderDetailsOff;
            _details.Visibility = Looks.SideUseful ? Visibility.Visible : Visibility.Collapsed;
        }

        (int, FileDateStyle) _format = Settings.Current.Written;

        public void Activated()
        {
            if (_format != Settings.Current.Written)
            {
                _format = Settings.Current.Written;
                ThemeChanged();   // (sizes and dates are written another way)
            }
            if (Keyboard.FocusedElement is TextBox) return;
            _comes = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                _comes = false;
                if (IsVisible) _active.ToList();
            }));
        }

        bool _comes;   // The page opens: the first panel gets the keyboard by itself then, and that does not make it the one in use.

        public void Detach()
        {
            _main.PreviewKeyDown -= PanelKeys;
            _main.PreviewKeyUp -= PanelKeys;
            _main.Deactivated -= LostKeys;
            _main.Activated -= BackToWindow;
            ++_askedLinux;
            if (_saves.IsEnabled) Remember();
            AppState.I.FilesChanged -= Told;
            AppState.I.TreeChanged -= Scanned;
            Pins.Changed -= PinsChanged;
            Labels.Changed -= LabelsChanged;
            foreach (var panel in _shown) panel.Detach();
        }

        public void ThemeChanged()
        {
            _look?.Stop();   // (written anew too)
            Pinned.Fill();
            foreach (var panel in _shown) panel.Relist();
        }

        public bool CanRefresh => true;
        public string RefreshTip => Words.Get("Read the open folders again (F5).");
        public void Refresh()
        {
            foreach (var panel in _shown)
                if (panel != _active)
                {
                    panel.Refresh();
                    _ = panel.RenewSizes();
                }
            _active.ReadAgain();
        }

        internal void FullScan() => FullScan(_active.Folder);

        /// <summary>Reads a folder again with everything in it.  Refresh lists the folder on show again: what is in the folders below comes from a scan.</summary>
        async void FullScan(string folder)
        {
            await _main.FullScanOf(folder);
            if (_main.IsClosed) return;
            foreach (var panel in _shown) panel.Refresh();
        }

        // SpaceTide itself changed files: the lists do not wait for Windows to tell, and a drive that can be unplugged is not watched.
        void Told(IReadOnlyCollection<string> paths, DateTime since) => FilesChanged(paths);
        internal void FilesChanged(IReadOnlyCollection<string> paths)
        {
            if (!IsVisible) return;
            foreach (var panel in _shown) panel.FilesChanged(paths);
        }

        // (another scan is open: it may know what the folders here hold)
        internal void Scanned()
        {
            foreach (var panel in _shown) panel.TakeSizes();
        }

        // (This PC lists the pinned folders under the drives)
        void PinsChanged()
        {
            foreach (var panel in _shown)
                if (panel.Folder == null && !panel.Finds || panel.DriveChanged) panel.Refresh();
                else
                {
                    panel.ShowPin();
                    panel.ShowTree(again: true);
                }
        }

        void LabelsChanged()
        {
            foreach (var panel in _shown) panel.Relist();
            ShowLook();
        }

        // ------------------------------------------------------------------ the panels as they were

        void Restore(string layout, string tabs, int active)
        {
            var kept = tabs.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Take(Most).ToList();
            while (kept.Count == 0 || kept.Count == 1 && layout.Length == 0) kept.Add(FilePanel.KeptOf(null));   // (at first two, each with the drives to choose from)
            var panels = kept.ConvertAll(New);
            _active = panels[Math.Min(active, panels.Count - 1)];
            Room.Fill(layout, panels.ToArray());
            Laid();
        }

        void Remember()
        {
            _saves.Stop();
            if (App.OneMore != null) return;     // (the panels to come back with are those of the first window)
            var s = Settings.Current;
            var (layout, tabs, active) = AsTheyAre;
            if (layout == s.CommanderLayout && tabs == s.CommanderTabs && active == s.CommanderActive) return;
            (s.CommanderLayout, s.CommanderTabs, s.CommanderActive) = (layout, tabs, active);
            s.Save();
        }

        (string Layout, string Tabs, int Active) AsTheyAre => (Room.Layout, string.Join("|", _shown.Select(panel => panel.Kept)), Array.IndexOf(_shown, _active));

        void Changed()
        {
            _saves.Stop();
            _saves.Start();
        }

        FilePanel New(string kept)
        {
            var panel = new FilePanel(_main, this) { MenuOf = MenuOf, MenuOfFolder = (at, path) => OfBranch(at, path), MenuOfStep = OfStep, MenuMore = PanelMenu, Kept = kept };
            panel.Used += used => { if (!_comes) Use(used); };
            panel.Choosing = Mark;
            panel.PanelChoice.ToolTip = Words.Get(ChooseFirst);
            panel.HeadClicked += Unmark;
            panel.PreviewMouseDown += (s, e) => { if (!_marked.Contains(panel) && !panel.OnChoice(e.OriginalSource)) Unmark(); };
            panel.Moved += moved =>
            {
                Changed();
                if (moved == _active) _main.UpdateNavigation();
                if (IsVisible) _main.OfferScanOf(moved.Folder);
                Tell();
            };
            panel.Picked += picked =>
            {
                Tell();
                if (picked == _active) ShowLook();
            };
            panel.Closing += one => ClosePanel(one);
            panel.TabClosed += (one, tab) => Closed(null, tab, one);
            panel.Adding += one => AddPanel(one);
            panel.Carried += Carry;
            panel.ClosePointed += (one, on) => Room.Mark(on && _shown.Contains(one) ? Room.PlaceOf(one) : default, lands: false);
            panel.Dropped += (paths, folder, move, ask) => _ = Put(paths, folder, move, ask);
            panel.ScanWanted += FullScan;
            panel.Act = act =>
            {
                Use(panel);
                return Do(act);
            };
            panel.ShowLinux(_linux);
            panel.Begin();
            return panel;
        }

        void Use(FilePanel panel)
        {
            if (panel == _active) return;
            _before = _active;
            _active = panel;
            foreach (var one in _shown) one.Active = one == panel;
            if (!_marked.Contains(panel)) Unmark();
            Changed();
            Tell();
            ShowLook();
            _main.UpdateNavigation();
            _main.SearchMoved();
        }

        /// <summary>The Search guide is open for the panel in use, or closed.</summary>
        internal void GuideChanged(bool open)
        {
            foreach (var panel in _shown) panel.SearchField.GuideOpen = open && panel == _active;
        }

        /// <summary>The panel that was in use before.  Null where only one is on show.</summary>
        FilePanel Last => _shown.Contains(_before) && _before != _active ? _before : _shown.FirstOrDefault(panel => panel != _active);

        /// <summary>The panel files are copied or moved to: the one in use before, or another where that shows the drives or the same folder.
        /// While its folder is still being opened it stays that one, and the files wait for it.</summary>
        FilePanel Other => Last is not { } last || Takes(last, _active) || last.Folder != null && !last.Opens && !last.Finds ? Last : _shown.FirstOrDefault(to => Takes(to, _active)) ?? last;

        static bool Takes(FilePanel to, FilePanel from) => CanHold(to, from) && to != from && (from.Finds || !FilePanel.Same(to.Folder, from.Folder));

        /// <summary>False for the drives and the inside of an archive: nothing can be put there.  A server takes what is on a drive.</summary>
        static bool CanHold(FilePanel to, FilePanel from) => to?.Opens == true && !Wsl.ReadOnly(to.Folder) && (!to.InZip || to.OnServer && !from.InZip);

        internal FilePanel Current => _active;
        internal TwoPanes Preview => Looks;
        internal Button Menu => _active.ViewButton;

        // ---- what several panels take part in: of two both, of more those that were marked, as nobody could tell which ones are meant

        readonly List<FilePanel> _marked = new List<FilePanel>();

        /// <summary>The panel where what goes into this folder is seen to come in: the one that shows it, else the closest one above it, else the one in use.</summary>
        internal FilePanel Receiving(string folder) =>
            _shown.OrderByDescending(panel => panel == _active).FirstOrDefault(panel => panel.Opens && FilePanel.Same(panel.Folder, folder)) ??
            _shown.Where(panel => panel.Opens && panel.Folder != null && PathScope.IsUnder(folder, panel.Folder)).OrderByDescending(panel => panel.Folder.Length).FirstOrDefault() ?? _active;

        /// <summary>Chooses the panel, or lets it go again.  False where there are not more than two.</summary>
        bool Mark(FilePanel panel)
        {
            if (_shown.Length < 3) return false;
            if (!_marked.Remove(panel)) _marked.Add(panel);
            ShowForSeveral();
            return true;
        }

        void Unmark()
        {
            if (_marked.Count == 0) return;
            _marked.Clear();
            ShowForSeveral();
        }

        /// <summary>Those that are meant, the one in use first.  Empty where that is not said yet.</summary>
        FilePanel[] Meant => _shown.Length == 2 ? new[] { _active, Last } : _marked.OrderByDescending(panel => panel == _active).ToArray();

        /// <summary>The two that are meant.  Null where there are more or less.</summary>
        (FilePanel One, FilePanel Other)? Two => Meant is { Length: 2 } two ? (two[0], two[1]) : null;

        const string ChooseFirst = "Check the panels you want to use, or Ctrl+click their headers.";
        internal string PanelHint => _shown.Length > 2 ? Words.Get(ChooseFirst) : _main.NavCommander.ToolTip as string;
        bool _ctrl;

        void PanelKeys(object sender, KeyEventArgs e)
        {
            if (!IsVisible || _shown.Length < 3 || e.IsRepeat) return;
            if (e.Key is Key.LeftCtrl or Key.RightCtrl)
            {
                _ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                ShowSelection();
            }
            else if (e.IsDown && e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None && _marked.Count > 0 &&
                !LargeLook && Keyboard.FocusedElement is not TextBox && (IsKeyboardFocusWithin || _head.IsKeyboardFocusWithin))
            {
                Unmark();
                e.Handled = true;
            }
        }

        void LostKeys(object sender, EventArgs e)
        {
            _ctrl = false;
            ShowSelection();
        }

        void ShowSelection()
        {
            bool show = _shown.Length > 2 && (_ctrl || _marked.Count > 0);
            _selection.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            _selection.IsEnabled = _marked.Count > 0;
            _selection.Content = Words.Get("Panels") + "  " + _marked.Count + " / " + _shown.Length;
        }

        void ShowForSeveral()
        {
            _marked.RemoveAll(panel => _shown.Length < 3 || !_shown.Contains(panel));
            foreach (var panel in _shown) panel.Marked = _marked.Contains(panel);
            ShowSelection();
            void Say(Button button, bool can, bool meant, string tip)
            {
                // Disabling the focused button would give the keyboard to the first panel.
                if (!can && button.IsKeyboardFocused) _active.ToList();
                button.IsEnabled = can;
                button.ToolTip = _shown.Length < 3 || meant ? tip : Words.Get(ChooseFirst);
            }
            Say(_swap, Two != null, Two != null, _swapTip);
            Say(_same, Meant.Length > 1, Meant.Length > 1, _sameTip);
            Say(_compare, Beside != null, Two != null, Beside != null ? _compareTip : Words.Get(Two is var (one, other) && one.Folder != null && FilePanel.Same(one.Folder, other.Folder)
                ? "Both panels show the same folder." : "Open a folder in both panels first."));
        }

        bool Asked(bool said)
        {
            if (!said && _shown.Length > 2) _main.Toast(Words.Get(ChooseFirst));
            return said;
        }

        internal void Swap()
        {
            if (!Asked(Two != null)) return;
            var (one, other) = Two.Value;
            Unmark();
            Swap(one, other);
        }

        internal void SameFolder()
        {
            var all = Meant;
            if (!Asked(all.Length > 1)) return;
            Unmark();
            foreach (var other in all.Skip(1)) other.Open(all[0].Folder);
        }

        void NextPanel(int way)
        {
            var next = _shown[(Array.IndexOf(_shown, _active) + way + _shown.Length) % _shown.Length];
            Use(next);
            next.ToList();
        }

        // ------------------------------------------------------------------ where one is

        public bool CanBack => _active.CanBack;
        public bool CanForward => _active.CanForward;
        public bool CanUp => _active.Folder != null || _active.Finds;
        public void Back() => _active.Back();
        public void Forward() => _active.Forward();
        public void Up() => _active.Up();
        public string Folder => _active.Folder;

        /// <summary>Opens a folder in the panel in use; one that is not there says so there.</summary>
        internal void Open(string folder, bool newTab = false)
        {
            _active.Open(folder, newTab: newTab);
            if (Keyboard.FocusedElement is not TextBox) _active.ToList();
        }

        // ------------------------------------------------------------------ files go from one list to the other

        /// <summary>Shows a folder that was chosen on another page, with these of its items picked.</summary>
        internal void Take(string folder, params string[] items)
        {
            string item = items.FirstOrDefault();
            foreach (var panel in _shown.OrderBy(one => one != _active))
                for (int i = 0; i < panel.Tabs.Count; i++)
                {
                    if (!FilePanel.Same(panel.Tabs[i].Path, folder)) continue;
                    Use(panel);
                    panel.GoTo(i);
                    panel.Open(folder, item);
                    panel.PickSoon(items);
                    panel.ToList();
                    return;
                }
            if (_active.Folder == null && !_active.Finds) _active.Open(folder, item);
            else _active.Add(folder, item);
            _active.PickSoon(items);
            _active.ToList();
        }

        internal void Transfer(bool move) => Transfer(_active, Other, move);

        /// <param name="to">null: asks for a folder.</param>
        void Transfer(FilePanel from, FilePanel to, bool move)
        {
            var paths = from.PickedPaths();
            if (paths.Length == 0 || !from.HoldsFiles || to != null && !CanHold(to, from)) return;
            if (move && (from.InZip || to?.OnServer == true || Array.Exists(paths, Wsl.ReadOnly))) return;
            string folder = to != null ? to.Folder : ScanSetDialog.PickFolder(_main, Words.Get("Choose the folder the items go into."), from.Folder);
            if (folder == null) return;
            _ = move ? from.Leaves(() => Put(paths, folder, true, false)) : Put(paths, folder, false, false);
        }

        /// <param name="ask">Dragged within one list, where a slip of the hand would move a folder.</param>
        /// <returns>Ends when they are there, or stay where they are.</returns>
        Task Put(string[] paths, string folder, bool move, bool ask)
        {
            if (_main.IsClosed) return Task.CompletedTask;
            if (PasteHere.ReadOnly(_main, folder)) return Task.CompletedTask;
            if (move && Array.Exists(paths, Wsl.ReadOnly)) { _main.Toast(Words.Get(Wsl.ReadOnlyNote)); return Task.CompletedTask; }
            if (FarFolder.FileOf(paths[0]) is { } file && file.Length < paths[0].Length) return ZipOut.Copy(_main, this, paths, folder);
            if (ServerFolder.Is(folder)) return ZipOut.Send(_main, this, paths, folder);
            if (ask && !Dialogs.Confirm(_main, string.Format(Words.Get("Move to {0}"), FilePanel.NameOf(folder)), folder, Words.Get("Move"), paths: paths)) return Task.CompletedTask;
            if (move)
            {
                Labels.Moving(paths, folder);
                LetGo();
            }
            if (PasteHere.Takes) return PasteHere.Give(_main, paths, folder, move);
            _main.CopyTo(paths, folder, move);
            return Task.CompletedTask;
        }

        int? _clicked;

        // (once the files have gone the next one is picked: a double click means the first ones alone)
        void Clicked(bool move)
        {
            int now = Environment.TickCount;
            bool twice = _clicked is int last && unchecked((uint)(now - last)) < 500;
            _clicked = now;
            if (!twice) Transfer(move);
        }

        void Copy_Click(object sender, RoutedEventArgs e) => Clicked(false);
        void Move_Click(object sender, RoutedEventArgs e) => Clicked(true);
        internal void DefaultAction() { if (CopyBtn.IsEnabled) Transfer(false); }

        /// <summary>What the buttons say and which of them can be pressed.</summary>
        void Tell()
        {
            if (_active == null || _shown.Length == 0) return;
            _exportAll.IsEnabled = _shown.Any(panel => panel.HasRows);
            Pinned.Tell(_active.Folder);
            var other = Other;
            int picked = _active.PickedCount;
            bool files = picked > 0 && _active.HoldsFiles, there = other == null || CanHold(other, _active), elsewhere = other == null || _active.Finds || !FilePanel.Same(other.Folder, _active.Folder);
            bool linux = Wsl.ReadOnly(_active.Folder) || Wsl.ReadOnly(_active.One?.Path);
            string to = other == null || !there ? null : Called(other);
            string why = !files ? Words.Get("Select files or folders first.") : Wsl.ReadOnly(other?.Folder) ? Words.Get(Wsl.ReadOnlyNote) : !there ? Words.Get("Open a folder in the other panel first.") : !elsewhere ? Words.Get("Both panels show the same folder.") : null;
            void Say(Button button, string ask, string named, string keys)
            {
                button.Content = new TextBlock { Style = V.StyleOf("OwnInk"), Text = to == null ? Words.Get(ask) : string.Format(Words.Get(named), to), TextTrimming = TextTrimming.CharacterEllipsis };
                button.IsEnabled = why == null;
                button.ToolTip = why ?? (other?.Folder == null ? null : other.Folder + "\n") + keys;
            }
            bool commander = Settings.Current.Keys == KeySet.Commander;
            Say(CopyBtn, "Copy to…", "Copy to {0}", commander ? "F5" : "Ctrl+Enter");
            Say(MoveBtn, "Move to…", "Move to {0}", commander ? "F6" : "Ctrl+Shift+Enter");
            bool zip = _active.InZip;
            if (linux || zip || other?.OnServer == true)
            {
                MoveBtn.IsEnabled = false;
                if (why == null) MoveBtn.ToolTip = Words.Get(linux ? Wsl.ReadOnlyNote : zip ? "Copy the files to a drive to change them." : "Files can only be copied to a server, not moved.");
            }
            NewFolder.IsEnabled = !linux && _active.Folder != null && !_active.Finds && (!zip || _active.OnServer);
            RenameBtn.IsEnabled = !linux && !zip && (files || picked == 1 && (_active.One?.Drive == null || DriveLabel.CanChange(_active.One.Path)));
            DeleteBtn.IsEnabled = files && !linux && !zip;
            NewFolder.ToolTip = RenameBtn.ToolTip = DeleteBtn.ToolTip = linux ? Words.Get(Wsl.ReadOnlyNote) : null;
            ShowForSeveral();
        }

        // Of several panels the one the files would go to shows itself.
        void Transfer_Over(object sender, MouseEventArgs e) =>
            Room.Mark(((UIElement)sender).IsMouseOver && _shown.Length > 2 && Other is { } to ? Room.PlaceOf(to) : default, lands: false);

        void ShowLook()
        {
            if (Looks.SideShown) _details.SetResourceReference(ForegroundProperty, "OnPick");
            else _details.ClearValue(ForegroundProperty);
            _details.SetResourceReference(BackgroundProperty, Looks.SideShown ? "SegmentOn" : "ActionBack");
            _details.SetResourceReference(BorderBrushProperty, Looks.SideShown ? "SegmentOnLine" : "ButtonLine");
            if (LargeLook) ShowIn(_large);
            if (!Looks.SideShown) { _look?.Stop(); return; }
            if (_look == null) LookRoom.Child = _look = NewLook(false, () => Looks.SideOpen = false);
            ShowIn(_look);
        }

        FileLook NewLook(bool large, Action close)
        {
            var look = new FileLook(large);
            look.Closing += close;
            look.Wanted += path => { if (FolderContents.ParentOf(path) is { } folder) _active.Open(folder, FileTree.NameIn(path)); };
            return look;
        }

        void ShowIn(FileLook look)
        {
            if (_active.One is { } row) look.Show(row, _active.HoldsFiles);
            else if (_active.PickedCount > 1) look.Show(string.Format(Words.Get("{0} selected"), _active.PickedCount.ToString("N0")), _active.SizeSaid, _active.Mapped(true));
            else if (_active.Finds) look.Show(Words.Get("Search results"), Words.Get("Select a file to see its details here."));
            else if (_active.Folder is { } folder) look.Show(folder, FilePanel.NameOf(folder), _active.Contents, _active.Mapped(false));
            else look.Show(Words.Get("This PC"), Words.Get("Select a file to see its details here."));
        }

        // ------------------------------------------------------------------ the large preview

        FileLook _large;
        Border _over;

        /// <summary>A film or sound that plays, in the details or large, is closed: something is about to happen to its file.</summary>
        void LetGo()
        {
            _look?.LetGo();
            _large?.LetGo();
        }

        /// <summary>What is picked, over the whole page.  The list keeps the keys: the arrows go on to the next file, Space or Esc ends it.</summary>
        internal bool LargeLook
        {
            get => _over?.IsVisible == true;
            set
            {
                if (value == LargeLook) return;
                if (_over == null)
                {
                    _large = NewLook(true, () => LargeLook = false);
                    _over = new Border { Child = new Plate { Style = V.StyleOf("PopCard"), Padding = default, Margin = new Thickness(28, 20, 28, 20), Child = _large } };
                    _over.SetResourceReference(BackgroundProperty, "Scrim");
                    _over.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == _over) LargeLook = false; };
                    Whole.Children.Add(_over);
                    Whole.PreviewKeyDown += (s, e) =>
                    {
                        if (!LargeLook || e.Key is not (Key.Escape or Key.Enter or Key.Space)) return;
                        LargeLook = false;
                        e.Handled = e.Key != Key.Enter;    // (that one opens the file)
                    };
                }
                _over.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                if (value) ShowIn(_large);
                else
                {
                    bool keys = _large.IsKeyboardFocusWithin;
                    _large.Stop();
                    if (keys) _active.ToList();
                }
            }
        }

    }
}
