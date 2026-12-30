using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>A tab: only where it is and was.  What is in its folder is read when it is shown.</summary>
    internal sealed class PanelTab
    {
        const int Most = 50;
        internal string Path;     // null: the drives of this PC
        internal string At;       // the item to go to there
        internal bool Kept;       // come back with its panel, and not opened by anyone yet
        internal string Key = Settings.Current.CommanderSort;
        internal bool Descending = Settings.Current.CommanderDown;
        internal string PlacesKey = Settings.Current.CommanderPlacesKey;
        internal bool PlacesDown = Settings.Current.CommanderPlacesDown;
        internal PanelView View = Settings.Current.CommanderFolderView;
        internal PanelView Places = Settings.Current.CommanderPlaces;
        // A change in Settings applies to new panels. Existing tabs keep their choices.
        internal bool Hidden = Settings.Current.CommanderHidden;
        internal bool Typing = Settings.Current.CommanderTyping;
        internal bool Inks = Settings.Current.CommanderInks;
        internal bool Bars = Settings.Current.CommanderBars;
        internal bool Counts = Settings.Current.CommanderCounts;
        internal bool FoldersOnly = Settings.Current.CommanderFoldersOnly;
        internal readonly GridColumns.Profile Columns = new GridColumns.Profile
        {
            Order = Settings.Current.CommanderColumnOrder,
            Widths = Settings.Current.CommanderColumnWidths
        };

        internal string Options
        {
            get
            {
                static char Flag(bool on) => on ? '1' : '0';
                return new string(new[] { Flag(Hidden), Flag(Typing), Flag(Inks), Flag(Bars), Flag(Counts), Flag(FoldersOnly), Flag(PlacesKey == "size"), Flag(PlacesDown) });
            }
            set
            {
                bool Read(int i, bool usual) => i < value.Length && (value[i] == '0' || value[i] == '1') ? value[i] == '1' : usual;
                Hidden = Read(0, Hidden);
                Typing = Read(1, Typing);
                Inks = Read(2, Inks);
                Bars = Read(3, Bars);
                Counts = Read(4, Counts);
                FoldersOnly = Read(5, FoldersOnly);
                PlacesKey = Read(6, PlacesKey == "size") ? "size" : "name";
                PlacesDown = Read(7, PlacesDown);
            }
        }
        internal Sought For;      // the search whose results it shows; null for what is in its folder
        internal readonly List<(string Path, string At, Sought For)> Back = new List<(string, string, Sought)>(), Forward = new List<(string, string, Sought)>();

        internal string Name => FilePanel.NameOf(Path);

        internal void Leave(string at)
        {
            Back.Add((Path, at, For));
            if (Back.Count > Most) Back.RemoveAt(0);
            Forward.Clear();
        }
    }

    /// <summary>A row, made when it comes into view.</summary>
    internal sealed class PanelRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        internal void SizeKnown()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Size)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Facts)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BarShare)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BarInk)));
        }

        readonly FolderContents _in;
        internal readonly int At, Place;

        readonly PanelTab _tab;
        internal PanelRow(FolderContents contents, int at, int place, PanelTab tab) => (_in, At, Place, _tab) = (contents, at, place, tab);

        public string Name => _in.Name(At);
        internal string Key => _in.Key(At);
        public string Path => _in.Path(At);
        internal bool IsFolder => _in.IsFolder(At);
        internal VolumeInfo Drive => _in.Drive(At);
        internal FolderEntry Entry => new FolderEntry { Attributes = _in.Attributes(At) };
        internal bool HasSize => _in.Size(At) >= 0;
        /// <summary>Another one means that it was changed.</summary>
        internal (long, long, uint) Stamp => (_in.Size(At), _in.Modified(At), _in.Attributes(At));
        public ItemSymbol Icon => _in.Sign(At) is var (sign, ink) && Labels.Of(Path) == null ? ItemSymbol.Own(sign, ink) : IsFolder && _in.IsLink(At) ? ItemSymbol.SharedName : ItemSymbol.ForPath(Path, IsFolder);
        /// <summary>It stands among the drives, not in a folder.</summary>
        internal bool IsPlace => _in.Places;
        /// <summary>The name of what was found, with what fits marked in it.</summary>
        public NameLine Line
        {
            get
            {
                var line = NameLine.Of(Name, _in.Query);
                line.Ink = Ink;
                return line;
            }
        }
        /// <summary>The folder it was found in.</summary>
        public string Where => _in.Where(At);
        public string Location => FileTree.FolderOf(Path);
        /// <summary>The label and the note it was given.</summary>
        public object Mark => Labels.Any ? Labels.Of(Path) : null;
        public string Size => _in.Size(At) is var size && size < 0 ? Drive?.Waits == true ? Words.Get("Reading the drive…") : "" : Drive != null ? string.Format(Words.Get("{0} free"), Format.Bytes(size)) : Format.Bytes(size);
        /// <summary>The color of its name, where files are colored by their type.</summary>
        public string Ink => _tab.Inks && !IsFolder && FileTypes.OfName(Name) is var kind && kind != FileCategory.Other ? "NameInk" + kind : null;
        long Modified => _in.Modified(At);
        /// <summary>What a tile says under the name.</summary>
        public string Facts
        {
            get
            {
                string size = Size;
                if (size.Length > 0 && Drive is { TotalBytes: > 0 } drive)
                    return string.Format(Words.Get("{0} of {1}"), size, Format.Bytes(drive.TotalBytes));
                string changed = _in.Found ? Where : Changed;
                return size.Length == 0 ? changed : changed.Length == 0 ? size : size + ", " + changed;
            }
        }
        public string Changed => Modified > 0 ? Settings.Current.LastChange(Modified) : "";
        public string When => Format.FromFileTime(Modified) is var date && date != default ? Format.Moment(date, true) : null;
        public string Type => _in.Type(At);
        public Brush Age => Core.Organize.Organizer.HasFileDate(Modified) ? ShareBars.Age(Modified) : null;
        public double Strength => _in.IsHidden(At) ? .55 : 1;
        // (a drive shows how full it is, as wherever one is chosen)
        public double BarShare => _in.Places ? _in.Used(At) : _tab.Bars ? _in.Share(At) : 0;
        public double BarWithin => 0;
        public Brush BarInk => BarShare > 0 && ShareBars.BehindRows ? ShareBars.Row(0, IsFolder ? FileCategory.Folder : FileTypes.OfName(Name), Modified) : null;
        public override string ToString() => Name;
    }

    /// <summary>
    /// One list of Commander.  It has tabs, each with its own way back; reads the folder on show off the window's thread and follows
    /// it by itself (<see cref="FolderWatch"/>).  What is done with the files is the page's.
    /// </summary>
    internal partial class FilePanel : UserControl, IInFolders
    {
        readonly MainWindow _main;
        readonly FrameworkElement _page;
        readonly HeaderSort _sort;
        readonly GridColumns _widths;
        readonly SearchBox _names;
        readonly DispatcherTimer _later;

        FolderContents _all;
        PanelTab _listed;          // the tab _all was read for
        (string Key, bool Descending) _listedSort;
        int[] _order;              // the places of its items in the order of the list; null: as they are
        int[] _shown = Array.Empty<int>();   // of those the ones that are listed
        int _hidden, _took;
        long _free = -1;
        CancellationTokenSource _reading;
        FolderWatch _watch;
        bool _live, _old = true, _active, _closes, _problem;

        internal readonly List<PanelTab> Tabs = new List<PanelTab> { new PanelTab() };
        internal int Current { get; private set; }
        internal PanelTab Tab => Tabs[Current];
        /// <summary>The folder on show; null for This PC.</summary>
        internal string Folder => Tab.Path;
        IEnumerable<string> IInFolders.OpenFolders => Folder == null ? new string[0] : new[] { Folder };

        /// <summary>The person is in this list now.</summary>
        internal event Action<FilePanel> Used;
        /// <summary>It shows another folder, or has other tabs.</summary>
        internal event Action<FilePanel> Moved;
        /// <summary>Other columns were chosen: all panels have the same ones.</summary>
        /// <summary>Other items are picked, or listed.</summary>
        internal event Action<FilePanel> Picked;
        /// <summary>One of several tabs was closed.</summary>
        internal event Action<FilePanel, PanelTab> TabClosed;
        /// <summary>Its last tab was closed.</summary>
        internal event Action<FilePanel> Closing;
        /// <summary>A folder is to be read again with everything in it.</summary>
        internal event Action<string> ScanWanted;
        /// <summary>Files dropped on it: which, into what folder, whether they move, and whether that is to be asked first.</summary>
        internal event Action<string[], string, bool, bool> Dropped;
        /// <summary>The menu of what is picked, or of the folder itself.</summary>
        internal Func<FilePanel, ContextMenu> MenuOf;
        /// <summary>The menu of a folder in its tree.</summary>
        internal Func<FilePanel, string, ContextMenu> MenuOfFolder;
        internal Func<FilePanel, FolderColumns.Step, FolderColumns.Column, ContextMenu> MenuOfStep;
        /// <summary>A key asks for something to be done with what is picked; false where it is nothing for that.</summary>
        internal Func<ItemMenu.Act, bool> Act;

        internal FilePanel(MainWindow main, FrameworkElement page)
        {
            (_main, _page) = (main, page);
            InitializeComponent();
            _names = new SearchBox { Tag = SearchBox.OfFiles };
            _names.FilterChanged += (s, e) => Refilter();
            _names.LeadsTo(Files);
            _search = new SearchBox { HasGuide = true, ToolTip = null };
            _main.Leads(_search);
            _search.FilterChanged += (s, e) => { if (!_setting) SearchTyped(); };
            _search.PreviewKeyDown += (s, e) =>
            {
                if (e.Handled) return;
                if (e.Key is Key.Enter or Key.Down) KeepWords();
                if (e.Key != Key.Escape || _search.Text.Length > 0) return;
                e.Handled = true;
                Search(false);
            };
            _search.LeadsTo(Files, () => _reading != null && _foundFor != Tab.For);
            (_nameCell, _foundCell, _where) = ((DataTemplate)Resources["NameCell"], (DataTemplate)Resources["FoundCell"], (GridViewColumn)Resources["WhereColumn"]);
            // (a search left on screen with results for a moment is offered again, as in Explore)
            _settle.Tick += (s, e) =>
            {
                _settle.Stop();
                KeepWords();
            };
            _names.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape || _names.Text.Length > 0) return;
                e.Handled = true;
                Filter(false);
            };
            ButtonMenu.Under(ViewButton, ViewMenu);
            Button Step(string icon, string tip, Action act)
            {
                var button = new Button { Style = V.StyleOf("IconButton"), ToolTip = tip, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
                ToolTipService.SetShowOnDisabled(button, true);
                button.Content = V.SignOn(button, icon, 14);
                button.Click += (s, e) => act();
                Steps.Children.Add(button);
                return button;
            }
            _back = Step("IcArrowLeft", Words.Get("Back to the previous folder (Alt+Left)"), Back);
            _forward = Step("IcArrowRight", Words.Get("Forward again, after Back (Alt+Right)"), Forward);
            _up = Step("IcArrowUp", Words.Get("Up one folder (Backspace)"), Up);
            _again = Step("IcRefresh", Words.Get("Refresh") + Words.Keyed(" (F5)"), ReadAgain);
            _more = new Button
            {
                Style = V.StyleOf("IconButton"), Width = 20, ClickMode = ClickMode.Press, ToolTip = Words.Get("More ways to refresh"), Focusable = false, VerticalAlignment = VerticalAlignment.Center,
                Content = new System.Windows.Shapes.Path { Style = V.StyleOf("DropdownChevron"), Margin = new Thickness(0, 1, 0, -1), Opacity = 1 }
            };
            ToolTipService.SetShowOnDisabled(_more, true);
            ButtonMenu.Under(_more, () =>
            {
                var menu = new ContextMenu();
                new PageMenu(menu.Items).AddFullScans(FullScans());
                return menu;
            });
            Steps.Children.Add(_more);
            _sort = new HeaderSort(Files, Sort).Column(NameColumn, "name", false).Column(SizeColumn, "size", true).Column(ChangedColumn, "changed", true).Column(TypeColumn, "type", false).Column(_where, "where", false);
            _sort.Set("name", false);
            _widths = new GridColumns(Files, "commander").Add(NameColumn, "name", min: 120)
                .Add(SizeColumn, "size", min: 66, max: 130, texts: () => Seen(row => row.Size), semiBold: true)
                .Add(ChangedColumn, "changed", min: 84, max: 190, texts: () => Seen(row => row.Changed), pad: 37)
                .Add(TypeColumn, "type", min: 70, max: 150, texts: () => Seen(row => row.Type)).Add(_where, "folder", min: 110).Fill(NameColumn, _where).GiveWay(TypeColumn, ChangedColumn)
                .Choose(_sort, NameColumn, column => column != TypeColumn).BarsTo(SizeColumn);
            _widths.ChoiceMade = () => Moved?.Invoke(this);
            Files.ContextMenuOpening += Files_ContextMenuOpening;   // (after the headers' own menu)
            _later = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _later.Stop();
            _later.Tick += (s, e) =>
            {
                if (_reading != null) return;   // (a slow folder that is written to is read to the end first, and then once more)
                _later.Stop();
                _ = Fill();
            };
            Strip.Chosen += at =>
            {
                Use();
                GoTo(at);
            };
            Strip.Closed += Close;
            Strip.Added += () =>
            {
                Use();
                Add(Folder);
            };
            Strip.MenuOf = TabMenu;
            Place.UseInHeader();
            Place.Above = () => Above().Select(path => (path, (Action)(() => Open(path))));
            Top.SizeChanged += (s, e) =>
            {
                FitPlace();
                if (Searches) ShowPlaces();   // (a narrow panel has no room for the menu beside the box)
                _main.PlaceStart();
            };
            SizeChanged += (s, e) =>
            {
                Foot.Visibility = ActualHeight < LowWithFoot ? Visibility.Collapsed : Visibility.Visible;
                FitColumns();
                if (_treeOpen && e.WidthChanged)
                {
                    FitTree();
                    ShowTree();
                }
            };
            AddButton.Content = V.SignOn(AddButton, "IcAddChart", 14);
            Files.PicksChanged += () =>
            {
                _notice = null;
                Tell();
            };
            // With one click a folder opens by its icon or its name, or as a tile by any part of it; beside the name a click picks it as ever.
            var dragged = ListSelection.OnRowClick(Files, item =>
            {
                KeepWords();
                Open(((PanelRow)item).Path);
            }, follow: item =>
            {
                string from = Folder;
                return () => Folder == from ? item : null;
            }, counts: (row, e) => Settings.Current.CommanderOneClick && row.Content is PanelRow item && OpensHere(item) && (_looks > PanelView.List || FileDrag.OnItem(row, e)));
            Files.FilesDragged = () =>
            {
                dragged();
                Drag();
            };
            Files.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 1) _pressedOn = (ListSelection.ItemAt(Files, e)?.Content as PanelRow)?.Path;
            };
            PreviewMouseDown += (s, e) =>
            {
                bool here = e.OriginalSource is Visual at && IsAncestorOf(at);   // (not in a menu it opened)
                // Checking a panel leaves the keyboard, Details and the transfer destination alone.
                if (OnChoice(e.OriginalSource)) return;
                if (e.ChangedButton == MouseButton.Left && Keyboard.Modifiers == ModifierKeys.Control && OnHead(e.OriginalSource, out _) && Choosing?.Invoke(this) == true)
                {
                    e.Handled = true;
                    return;
                }
                Use();
                // (a press beside the rows gives no list the keyboard: Del and Ctrl+V would still mean the panel used before)
                if (here && !(Files.IsMouseOver ? Files : (UIElement)this).IsKeyboardFocusWithin) Files.Focus();
            };
            GotKeyboardFocus += (s, e) => Use();
            AttachDrops();
        }

        readonly Button _back, _forward, _up, _again, _more;   // the way through its folders, as over every other page

        /// <summary>Its folder can be read by a scan: what is in an archive or on a server cannot.</summary>
        internal bool CanScan => Folder != null && Searchable;
        /// <summary>It is too narrow for the arrow beside Refresh.</summary>
        internal bool LacksScans => CanScan && _more.Visibility != Visibility.Visible;

        /// <summary>What a full scan can read from here: the folder on show, and its drive.</summary>
        internal IEnumerable<(string Place, Action Read)> FullScans()
        {
            string folder = Folder, drive = Root, all = MainWindow.FullScanReads(folder);
            yield return (all, () => ScanWanted?.Invoke(folder));
            if (!Same(all, drive) && Same(all, folder)) yield return (drive, () => ScanWanted?.Invoke(drive));
        }

        WslMount[] _linux = Array.Empty<WslMount>();

        internal void ShowLinux(WslMount[] places)
        {
            _linux = places;
            LinuxPlaces.Children.RemoveRange(1, LinuxPlaces.Children.Count - 1);
            foreach (var place in places)
            {
                string path = place.Path;
                var button = new Button
                {
                    Style = V.StyleOf("Bare"), Padding = V.Space(7, 3, 7, 3), Margin = V.Space(2, 1, 2, 1),
                    ToolTip = path + "\n" + Words.Get(Wsl.ReadOnlyNote), Tag = path, ContextMenu = new ContextMenu(),
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            new ItemIcon { Symbol = ItemSymbol.ForPath(path, true), Margin = V.Space(right: 6) },
                            new TextBlock { Text = place.Name, MaxWidth = 160, TextTrimming = TextTrimming.CharacterEllipsis,
                                VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight }
                        }
                    }
                };
                if (place.Partition && button.Content is StackPanel row)
                    row.Children.Add(new TextBlock { Text = place.Distro, Margin = V.Space(left: 6), Foreground = V.Res("Muted"),
                        MaxWidth = 96, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
                System.Windows.Automation.AutomationProperties.SetName(button, place.Name);
                button.Click += (s, e) => Open(path);
                button.MouseDown += (s, e) =>
                {
                    if (e.ChangedButton != MouseButton.Middle) return;
                    e.Handled = true;
                    Add(path, go: false);
                };
                button.ContextMenuOpening += (s, e) => button.ContextMenu = MenuOfFolder(this, path);
                LinuxPlaces.Children.Add(button);
            }
            ShowLinuxSection();
            if (_columns != null) ShowColumns();
            if (_tree != null) ShowTree();
        }

        void ShowLinuxSection() => Linux.Visibility = _linux.Length != 0 && Folder == null && !Finds ? Visibility.Visible : Visibility.Collapsed;

        void ShowSteps()
        {
            ShowLinuxSection();
            (_back.IsEnabled, _forward.IsEnabled, _up.IsEnabled, _more.IsEnabled) = (CanBack, CanForward, Folder != null || Finds, CanScan);
            ShowPin();
        }

        /// <summary>The pin at the end of the path: full where the folder is pinned.  (A narrow panel has it in its menu and on Ctrl+D.)</summary>
        internal void ShowPin()
        {
            bool offered = Folder != null && FarFolder.FileOf(Folder) == null;
            PinButton.Visibility = offered && Top.ActualWidth >= 430 ? Visibility.Visible : Visibility.Collapsed;
            if (!offered) return;
            bool pinned = Pins.Has(Folder);
            PinButton.ToolTip = Pins.Offer(Folder) + Words.Keyed(" (Ctrl+D)");
            if (PinButton.Tag is bool shown && shown == pinned) return;
            PinButton.Tag = pinned;
            if (_away != null) SayAway();   // (which offers to take the pin off)
            PinButton.Content = V.SignOn(PinButton, pinned ? "IcPin" : "IcPinLine", 14);
            if (pinned) PinButton.SetResourceReference(ForegroundProperty, "Accent");
            else PinButton.ClearValue(ForegroundProperty);
        }

        void Pin_Click(object sender, RoutedEventArgs e) => Pins.Toggle(_main, Folder);

        const double Narrow = 330, LeastName = 130;   // narrower than this, or where the folder's own name has less, the drive is told by its sign alone
        const double LowWithFoot = 200;   // lower than this, a panel leaves the line under its list to its files

        void FitPlace()
        {
            double room = Top.ActualWidth;
            ViewButton.Content = room < 490 ? null : Words.Get("Options");
            _again.Visibility = room < 380 ? Visibility.Collapsed : Visibility.Visible;
            _more.Visibility = room < 400 ? Visibility.Collapsed : Visibility.Visible;
            _forward.Visibility = room < 300 ? Visibility.Collapsed : Visibility.Visible;
            ShowBoxButton();
            ShowPin();
            Place.MaxWidth = Math.Max(110, (room - Steps.Children.OfType<Button>().Sum(step => step.Width)) * .55);
            bool within = Folder != null && FolderContents.ParentOf(Folder) != null;
            Place.Brief = within && room < Narrow;
            if (!within || room < Narrow || room > 2 * Narrow) return;
            var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
            foreach (UIElement part in ((Panel)WayRoom.Parent).Children)
            {
                part.Measure(any);
                if (part != WayRoom) room -= part.DesiredSize.Width;
            }
            Place.Brief = room - ListTop.Start < Math.Min(Way.Least, LeastName) + Way.ForMore;
        }

        IEnumerable<string> Seen(Func<PanelRow, string> text)
        {
            if (Files.ItemsSource is LazyRows<PanelRow> rows)
                for (int i = 0; i < Math.Min(150, rows.Count); i++) yield return text(rows.Made(i) ?? new PanelRow(_all, _shown[i], i, Tab));
        }

        internal static string NameOf(string folder) => folder == null ? Words.Get("This PC") : ScanSet.IsDriveRoot(folder) ? LocationButton.DriveName(folder) : ExploreView.ShortName(folder);

        internal static bool Same(string one, string other) => one == null || other == null ? one == other : PlaceFinder.SamePath(one, other);

        void Use()
        {
            if (!_active) Used?.Invoke(this);
        }

        /// <summary>Only the panel in use has an outline. Check marks are independent of the keyboard.</summary>
        internal bool Active
        {
            get => _active;
            set
            {
                if (_active == value) return;
                _active = value;
                ShowOutline();
            }
        }

        void ShowOutline() => Outline.Visibility = _active && _closes ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>One of those that were chosen for what several panels take part in.</summary>
        internal bool Marked
        {
            get => PanelChoice.IsChecked == true;
            set { if (Marked != value) PanelChoice.IsChecked = value; }
        }

        internal bool OnChoice(object source) => source is Visual part && (part == PanelChoice || PanelChoice.IsAncestorOf(part));
        void PanelChoice_Click(object sender, RoutedEventArgs e) => Choosing?.Invoke(this);

        /// <summary>Its box or its head with Ctrl was clicked.</summary>
        internal Func<FilePanel, bool> Choosing;
        /// <summary>Its head was clicked.</summary>
        internal event Action HeadClicked;

        /// <summary>The page has other panels: this one can be moved and closed.</summary>
        internal bool Closes
        {
            set
            {
                _closes = value;
                CloseButton.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                Grip.Visibility = value ? Visibility.Visible : Visibility.Hidden;
                ShowOutline();
            }
        }

        /// <summary>The page is on show.  Out of sight nothing is read or watched.</summary>
        internal void Live(bool live)
        {
            if (_live == live) return;
            _live = live;
            if (live)
            {
                if (_old) _ = Fill();
                ShowTree(again: true);
                ShowColumns(again: true);   // (what is in them may have changed meanwhile, and whether hidden ones are wanted)
                return;
            }
            _later.Stop();
            _reading?.Cancel();
            StopCounting();
            LetGo();
            _old = true;
        }

        void LetGo()
        {
            _watch?.Dispose();
            _watch = null;
        }

        internal void Detach()
        {
            Live(false);
            _settle.Stop();
            (Files.ItemsSource as LazyRows<PanelRow>)?.LetGo();
            _widths.Detach();
        }

        // ------------------------------------------------------------------ tabs, and the way from folder to folder

        internal void AddColumns(PageMenu menu) => _widths.AddChoices(menu);

        // What stands between the parts of the kept tabs, and ends a line of the settings.  Windows allows none of it in a name, but a server does.
        const string Parts = "\"<>|*?\r\n";

        /// <summary>A folder as it is written in the kept tabs: each of <see cref="Parts"/> as a " and its number.</summary>
        internal static string Written(string path, bool back = false)
        {
            if (path == null || path.IndexOfAny(Parts.ToCharArray()) < 0) return path;
            for (int i = 0; i < Parts.Length; i++)
            {
                // (the " itself is the first one written, and the last one read)
                int n = back ? Parts.Length - 1 - i : i;
                path = back ? path.Replace("\"" + n, Parts[n].ToString()) : path.Replace(Parts[n].ToString(), "\"" + n);
            }
            return path;
        }

        /// <summary>A panel with this folder alone; null for the drives of this PC.</summary>
        internal static string KeptOf(string folder) => (Settings.Current.CommanderNavigation switch
        {
            PanelNavigation.Tree => "0+>",
            PanelNavigation.Columns => "0->",
            _ => "0>"
        }) + Written(folder);

        /// <summary>Its tabs as they were: the one on show, "+" with the folder tree or "-" with the folder columns, then each folder,
        /// its views, list options, column order and widths separated by "?", and sorting after "*".</summary>
        internal string Kept
        {
            get => Current + (_treeOpen ? "+>" : _columnsOpen ? "->" : ">") + string.Join(">", Tabs.Select(tab => Written(tab.Path) +
                "?" + (int)tab.View + "?" + (int)tab.Places + "?" + tab.Options +
                (tab.Columns.Order == null && tab.Columns.Widths == null ? "" : "?" + (tab.Columns.Order ?? "-") + "?" + (tab.Columns.Widths ?? "-")) +
                (tab.Descending ? "*-" + tab.Key : tab.Key != "name" ? "*" + tab.Key : "")));
            set
            {
                var parts = value.Split('>');
                if (parts.Length < 2) return;
                Tabs.Clear();
                foreach (string part in parts.Skip(1))
                {
                    int star = part.IndexOf('*');   // (in no path as it is written)
                    string path = star < 0 ? part : part.Substring(0, star), key = star < 0 ? "" : part.Substring(star + 1).TrimStart('-');
                    int view = path.IndexOf('?');
                    var tab = new PanelTab { Kept = true, Path = path.Length == 0 || view == 0 ? null : Written(view < 0 ? path : path.Substring(0, view), back: true) };
                    if (view >= 0)
                    {
                        // A saved tab omits its sort suffix when it was in name order.
                        (tab.Key, tab.Descending) = ("name", false);
                        var views = path.Substring(view + 1).Split('?');
                        if (int.TryParse(views[0], out int looks) && looks >= 0 && looks < Looks.Length) tab.View = (PanelView)looks;
                        if (views.Length >= 2 && int.TryParse(views[1], out int places) && places >= 0 && places < Looks.Length) tab.Places = (PanelView)places;
                        if (views.Length >= 3) tab.Options = views[2];
                        if (views.Length >= 4 && views[3] != "-") tab.Columns.Order = views[3];
                        if (views.Length >= 5 && views[4] != "-") tab.Columns.Widths = views[4];
                    }
                    if (_sort.HasKey(key)) (tab.Key, tab.Descending) = (key, part[star + 1] == '-');
                    Tabs.Add(tab);
                }
                Current = int.TryParse(parts[0].TrimEnd('+', '-'), out int at) && at >= 0 && at < Tabs.Count ? at : 0;
                TreeOpen = parts[0].EndsWith("+");
                ColumnsOpen = parts[0].EndsWith("-");
            }
        }

        /// <summary>Opens a folder in this tab, or in one of its own.</summary>
        /// <param name="select">The item to go to there.</param>
        internal void Open(string folder, string select = null, bool newTab = false, bool remember = true)
        {
            if (newTab) { Add(folder, select); return; }
            if (select != null && Opens && Same(folder, Folder)) { GoTo(select); return; }
            var tab = Tab;
            if (Finds) KeepWords();
            if (remember && (Finds || !Same(folder, tab.Path))) tab.Leave(Focused?.Key);
            (tab.Path, tab.At, tab.For) = (folder, select, null);
            Show();
        }

        internal void Add(string folder, string select = null, bool go = true)
        {
            Tab.At = Focused?.Key;
            Tabs.Insert(Current + 1, new PanelTab { Path = folder, At = select, Key = Tab.Key, Descending = Tab.Descending, View = Tab.View, Places = Tab.Places,
                Options = Tab.Options, Columns = { Order = Tab.Columns.Order, Widths = Tab.Columns.Widths } });
            if (go) Current++;
            if (go) Show();
            else
            {
                ShowTabs();
                Moved?.Invoke(this);
            }
        }

        internal void GoTo(int at)
        {
            if (at == Current || at < 0 || at >= Tabs.Count) return;
            Tab.At = Focused?.Key;
            Current = at;
            Show();
        }

        internal void Close(int at)
        {
            if (Tabs.Count == 1)
            {
                if (_closes) Closing?.Invoke(this);   // (Ctrl+W)
                return;
            }
            Leave(at);
        }

        /// <summary>A tab goes.</summary>
        /// <param name="closed">False for one that goes to another panel.</param>
        void Leave(int at, bool closed = true)
        {
            if (at == Current) Tab.At = Focused?.Key;
            if (closed) TabClosed?.Invoke(this, Tabs[at]);
            bool shown = at == Current;
            Tabs.RemoveAt(at);
            if (at < Current || Current == Tabs.Count) Current--;
            if (shown) Show();
            else
            {
                ShowTabs();
                Moved?.Invoke(this);
            }
        }

        void Step(List<(string Path, string At, Sought For)> from, List<(string Path, string At, Sought For)> to)
        {
            if (from.Count == 0) return;
            var tab = Tab;
            to.Add((tab.Path, Focused?.Key, tab.For));
            (tab.Path, tab.At, tab.For) = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            Show();
        }

        internal bool CanBack => Tab.Back.Count > 0;
        internal bool CanForward => Tab.Forward.Count > 0;
        internal void Back() => Step(Tab.Back, Tab.Forward);
        internal void Forward() => Step(Tab.Forward, Tab.Back);
        internal void Up()
        {
            if (Finds) { Search(false); return; }   // (up out of the results: the folder they were looked for in)
            if (Folder is not { } from) return;
            string to = FolderContents.ParentOf(from);
            Open(to, to == null ? from : FileTree.NameIn(from.TrimEnd('\\')));
        }

        void Show()
        {
            // Never leave the last folder's selection available under the new path while it opens.
            if (_problem || _all != null && (_listed != Tab || !Same(_all.Folder, Folder) || (_all.Found ? _foundFor : null) != Tab.For)) ClearRows(false);
            ShowSought();
            EndPath();
            ShowTabs();
            ShowWay();
            ShowSteps();
            ShowColumns();
            ShowTree();
            ShowView();
            _sort.Set(Sorting.Key, Sorting.Descending);
            _widths.ShowProfile(Tab.Columns);
            _ = Fill();
            Moved?.Invoke(this);
        }

        /// <summary>For the first time.</summary>
        internal void Begin()
        {
            ShowTabs();
            ShowWay();
            ShowSteps();
            ShowView();
            _sort.Set(Sorting.Key, Sorting.Descending);
            _widths.ShowProfile(Tab.Columns);
            _old = true;
            if (_live) _ = Fill();
        }

        FolderColumns _columns;

        /// <summary>The folders above the one on show, in columns over the list, where they are wanted.</summary>
        internal void ShowColumns(bool again = false)
        {
            if (!_columnsOpen)
            {
                AboveList.Child = _columns = null;
                return;
            }
            if (!_live) return;
            if (_columns == null)
            {
                AboveList.Child = _columns = new FolderColumns();
                _columns.Chosen += (path, folder) =>
                {
                    if (folder) Open(path);
                    else Open(FileTree.FolderOf(path), select: FileTree.NameIn(path));
                };
                _columns.Opened += OpenStep;
                _columns.MenuOf = (step, column) => MenuOfStep(this, step, column);
                FitColumns();
            }
            _columns.Linux = _linux;
            _columns.Mark(PickedFile);
            _columns.Show(Folder, ShowsHidden, Tab.FoldersOnly, again);
        }

        string PickedFile => One is { IsFolder: false } file ? file.Path : null;

        // The files come first: the columns have the height that is left beside a few rows of them, and go where that is next to nothing.
        void FitColumns()
        {
            if (_columns == null) return;
            double room = ActualHeight - Top.ActualHeight - 160;
            _columns.Height = Math.Min(150, Math.Max(0, room));
            _columns.Visibility = room < 66 ? Visibility.Collapsed : Visibility.Visible;
        }

        void ShowTabs()
        {
            Strip.Show(Tabs.ConvertAll(tab => (tab.Name, tab.Path ?? Words.Get("This PC"))), Current);
            System.Windows.Automation.AutomationProperties.SetName(PanelChoice, Words.Get("Panels") + " · " + Tab.Name);
        }

        // The folders above the one on show, up to its drive.
        IEnumerable<string> Above()
        {
            for (string at = Folder; at != null && (at = FolderContents.ParentOf(at)) != null;) yield return at;
        }

        void ShowWay()
        {
            string folder = Folder, root = Above().LastOrDefault();   // (the drive is the button before the way)
            if (folder == null)
            {
                Place.SetTarget(null);
                Place.SetSummary(Words.Get("This PC"), Words.Get("Choose folders and drives"));
            }
            else if (root == null) Place.SetTarget(folder);
            else Place.SetInside(folder, root, () => Open(root));
            Way.Show(root == null ? new List<(string, string, Action)>() :
                new[] { folder }.Concat(Above()).Where(at => at != root).Select(at => (ExploreView.ShortName(at), at, (Action)(() => Open(at)))).ToList(), after: true);
            FitPlace();
        }

        ContextMenu TabMenu(int at)
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            m.Add(Words.Get("New tab"), () => Add(Folder), "IcPlus", keys: "Ctrl+T");
            if (Tabs[at].Path is string path && FarFolder.FileOf(path) == null) Pins.AddTo(m, _main, path);
            m.Add(Words.Get("Close tab"), () => Close(at), "IcClose", keys: at == Current ? "Ctrl+W" : null, enabled: Tabs.Count > 1);
            m.Add(Words.Get("Close other tabs"), () =>
            {
                var tab = Tabs[at];
                bool shown = at == Current;
                foreach (var other in Tabs) if (other != tab) TabClosed?.Invoke(this, other);
                Tabs.RemoveAll(other => other != tab);
                Current = 0;
                if (shown) { ShowTabs(); Moved?.Invoke(this); }
                else Show();
            }, enabled: Tabs.Count > 1);
            m.Line();
            MenuMore(this, m);
            return menu;
        }

        /// <summary>What the page has for a whole panel, at the end of the menu of its tabs.</summary>
        internal Action<FilePanel, PageMenu> MenuMore;

        // ------------------------------------------------------------------ its head: the panel or a tab is moved by it

        /// <summary>The panel is taken hold of at this point of its head, or by this one of several tabs; -1 for all of it.</summary>
        internal event Action<FilePanel, int, Point> Carried;
        /// <summary>One more panel is wanted beside this one.</summary>
        internal event Action<FilePanel> Adding;
        /// <summary>The pointer is on the cross that closes it, or left it.</summary>
        internal event Action<FilePanel, bool> ClosePointed;

        Point? _pressed;
        int _pressedTab;

        void Head_Pressed(object sender, MouseButtonEventArgs e)
        {
            _pressed = null;
            if (!OnHead(e.OriginalSource, out _pressedTab)) return;
            HeadClicked?.Invoke();
            _pressed = e.GetPosition(this);
            if (_pressedTab < 0) Head.CaptureMouse();   // (a quick hand is out of it with the first move; a tab holds the mouse itself)
        }

        /// <summary>Whether this is part of its head, and not of a button there.</summary>
        /// <param name="tab">The tab it is on, or -1.</param>
        bool OnHead(object source, out int tab)
        {
            var part = source as DependencyObject;
            tab = part == null ? -1 : Strip.TabAt(part);
            for (; part != null && part != Head; part = FileDrag.Above(part))
                if (part == PanelChoice || part is Button button && (tab < 0 || button != Strip[tab])) return false;
            return part != null;
        }

        void Head_LetGo(object sender, MouseButtonEventArgs e)
        {
            _pressed = null;
            Head.ReleaseMouseCapture();
        }

        void Head_Lost(object sender, MouseEventArgs e) => _pressed = null;

        void Head_Moved(object sender, MouseEventArgs e)
        {
            if (_pressed is not { } from) return;
            if (e.LeftButton != MouseButtonState.Pressed) { _pressed = null; return; }
            var way = e.GetPosition(this) - from;
            if (Math.Abs(way.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(way.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _pressed = null;
            Carried?.Invoke(this, Tabs.Count > 1 ? _pressedTab : -1, from);
        }

        void Head_RightClick(object sender, MouseButtonEventArgs e)
        {
            if (e.Handled || Strip.TabAt((DependencyObject)e.OriginalSource) >= 0) return;
            e.Handled = true;
            var menu = TabMenu(Current);
            menu.PlacementTarget = Head;
            menu.IsOpen = true;
        }

        void Close_Click(object sender, RoutedEventArgs e) => Closing?.Invoke(this);
        void Add_Click(object sender, RoutedEventArgs e) => Adding?.Invoke(this);
        void Close_Over(object sender, MouseEventArgs e) => ClosePointed?.Invoke(this, CloseButton.IsMouseOver);

        /// <summary>Over its head, a tab let go comes in among the others: before which one, and the line in the room that shows it.</summary>
        /// <param name="on">On the tabs themselves, not beside them.</param>
        internal bool OverHead(UIElement room, Point at, out bool on, out int before, out Rect line)
        {
            var inside = room.TranslatePoint(at, Head);
            double x = room.TranslatePoint(at, Strip).X;
            on = Strip.OnTabs(x);
            before = Strip.Before(x, out line);
            line = new Rect(Strip.TranslatePoint(line.Location, room), line.Size);
            return inside.Y >= 0 && inside.Y < Head.ActualHeight;
        }

        /// <summary>Takes one of several tabs out, to be put elsewhere with its way back.</summary>
        internal PanelTab Release(int at)
        {
            var tab = Tabs[at];
            Leave(at, closed: false);
            return tab;
        }

        internal void Join(IReadOnlyList<PanelTab> tabs, int before, int show)
        {
            Tab.At = Focused?.Key;
            Tabs.InsertRange(before, tabs);
            Current = before + show;
            Show();
        }

        /// <summary>One of its tabs in another place among them.</summary>
        internal void Reorder(int from, int before)
        {
            var (tab, current) = (Tabs[from], Tab);
            Tabs.RemoveAt(from);
            Tabs.Insert(before > from ? before - 1 : before, tab);
            Current = Tabs.IndexOf(current);
            ShowTabs();
            Moved?.Invoke(this);
        }

        // ------------------------------------------------------------------ the place: its menu, and its path typed

        void Place_Click(object sender, RoutedEventArgs e) => ChoosePlace();

        /// <summary>The place chosen in the menu of the button before the way: a drive, a folder or (null) This PC.</summary>
        internal void ShowPlace(string place)
        {
            Open(place);
            ToList();
        }

        void WayRoom_Click(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource == WayRoom) EditPath();
        }

        internal void ChoosePlace() => _main.OfferLocations(Place, "commander", panel: this);

        /// <summary>The path as text, to type or paste another.</summary>
        internal void EditPath()
        {
            Way.Visibility = Visibility.Hidden;
            PathBox.Visibility = Visibility.Visible;
            PathBox.Text = Folder ?? "";
            PathBox.Focus();
            PathBox.SelectAll();
        }

        void EndPath()
        {
            Way.Visibility = Visibility.Visible;
            PathBox.Visibility = Visibility.Collapsed;
        }

        void PathBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (e.NewFocus is not System.Windows.Controls.Primitives.MenuBase and not MenuItem) EndPath();
        }

        async void PathBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter && e.Key != Key.Escape) return;
            e.Handled = true;
            string text = Environment.ExpandEnvironmentVariables(PathBox.Text.Trim().Trim('"')), folder = Folder;
            ToList();
            EndPath();
            if (e.Key == Key.Escape || text.Length == 0) return;
            if (text.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("sftp://", StringComparison.OrdinalIgnoreCase) || ServerFolder.Is(text) && !ServerFolder.Knows(text))
            {
                ServerDialog.Ask(_main, text, to => Open(to));
                return;
            }
            var (to, item) = await Task.Run(() => Meant(text, folder));
            if (to != null)
            {
                if (Folder == folder) Open(to, item);
                return;
            }
            // (from within an archive: in the folder that has it)
            bool ran = false;
            if (!ServerFolder.Is(folder))
                try
                {
                    ran = await Task.Run(() => ShellOps.Run(text, folder == null ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                        : PackedFolder.FileOf(folder) is { } archive ? FileTree.FolderOf(archive) : folder));
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException) { }
            // A command can contain credentials or expanded environment variables.
            if (!ran) _main.Toast(Words.Get("Check the path"), kind: NoteKind.Problem);
        }

        /// <summary>The folder a typed path means, and the file in it if it is one.</summary>
        static (string Folder, string Item) Meant(string text, string from)
        {
            try
            {
                if (ServerFolder.Is(text)) return (text.TrimEnd('\\'), null);
                if (text.Length == 2 && text[1] == ':') text += "\\";
                string path = Path.GetFullPath(from == null || Path.IsPathRooted(text) ? text : FileTree.Join(from, text));
                if (path.Length > 3) path = path.TrimEnd('\\');
                if (ServerFolder.Is(path)) return (path, null);
                if (!Core.Scanning.WslSessions.CanRead(path)) return default;
                if (Directory.Exists(path)) return (Spelled(path), null);
                if (File.Exists(path)) return (Spelled(FolderContents.ParentOf(path)), FileTree.NameIn(path));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException) { }
            return default;
        }

        // A typed path with its names as they are on the drive ("c:\users" is "C:\Users").
        static string Spelled(string path)
        {
            if (FolderContents.ParentOf(path) is not { } above) return path.Length == 3 ? path.ToUpperInvariant() : path;
            string name = FileTree.NameIn(path);
            try { name = Directory.EnumerateDirectories(above, name).Select(FileTree.NameIn).FirstOrDefault(one => string.Equals(one, name, StringComparison.OrdinalIgnoreCase)) ?? name; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return FileTree.Join(Spelled(above), name);
        }

        // ------------------------------------------------------------------ what is in the folder

        void ClearRows(bool problem)
        {
            StopCounting();
            (_all, _order, _listed, _free, _coming) = (null, null, null, -1, null);
            (_foundFor, _found, _unscanned, _said, _stops) = (null, new List<PlaceFinder.Found>(), null, null, null);
            Choose();
            var rows = Files.ItemsSource as LazyRows<PanelRow>;
            Files.ItemsSource = null;
            rows?.LetGo();
            _problem = problem;
            EndAway();
            None.Say(problem ? Words.Get("Couldn’t open this folder. Choose a different location.") : null);
            Tell();
        }

        Away _away;   // what happened to a folder that did not open, as far as it is known

        void EndAway()
        {
            if (_away == null) return;
            _away = null;
            None.Sign = Visuals.Icon("IcFolderOpen");
        }

        /// <summary>The drive of the folder came back, or went away: the panel shows something else then.</summary>
        internal bool DriveChanged => Folder != null && !Finds && Pins.Connected(Folder) == (_away?.Drive == true);

        /// <summary>What happened to the folder, and what can be done about it here.</summary>
        void SayAway()
        {
            if (!_away.Drive && !_away.Gone) return;
            None.Sign = Visuals.Icon(_away.Drive ? "IcDrive" : "IcFolderOpen");
            string way = _away.Gone ? Pins.Has(Folder) ? Pins.Offer(Folder) : null : _away.Far ? Words.Get("Try again") : null;
            None.Say(_away.Title(whole: false), _away.Why(waits: true), way, () =>
            {
                if (_away.Gone) Pins.Toggle(_main, Folder);
                else Refresh();
            });
        }

        /// <summary>Reads the folder on show and lists it: what was picked there and is still in it stays picked.</summary>
        /// <param name="read">False for another order of what was read.</param>
        async Task Fill(bool read = true)
        {
            if (Tab.For is { } sought)
            {
                await Find(sought, read);
                return;
            }
            // Sorting must not discard a pending change or cancel the read that was picking it up.
            read |= _later.IsEnabled || _reading != null;
            _later.Stop();
            if (!_live) { _old = true; return; }
            _reading?.Cancel();
            using var stop = _reading = new CancellationTokenSource();
            var (tab, token) = (Tab, stop.Token);
            string folder = tab.Path;
            string why = null;
            bool kept = tab.Kept;
            tab.Kept = false;
            var sort = Sorting;
            if (sort != (_sort.Key, _sort.Descending)) _sort.Set(sort.Key, sort.Descending);
            bool again = _all is { Found: false } && _listed == tab && Same(_all.Folder, folder);
            if (!again) _notice = null;
            var (had, counted) = (read || !again ? null : _all, again && Counts ? _all : null);
            var scan = folder == null || had != null ? default : PlaceFinder.Held(folder);
            // Snapshot both parts together on the UI thread. A filter never changes the underlying order.
            var named = again && folder != null && _listedSort == ("name", false) ? (_all, _order) : default;
            if (_watch != null && !(_watch.Works && Same(_watch.Folder, folder))) LetGo();
            var watch = _watch;
            var pinned = folder == null ? Pins.All.ToArray() : null;
            int began = Environment.TickCount;
            (FolderContents All, int[] Order, FolderWatch Watch, long Free) found = default;
            using (Loading.Begin(_page, Words.Get("Opening the folder…"), report: false, delayBar: true))
                try
                {
                    found = await Task.Factory.StartNew(() => StuckCalls.Guard(token, calls =>
                    {
                        if (Wsl.ReadOnly(folder) && Core.Scanning.WslSessions.Current is { } sessions)
                        {
                            string issue = Wsl.TryParse(folder, out string distro, out _) ?
                                sessions.OpenSession(distro, start: false, token).GetAwaiter().GetResult() : Core.Scanning.WslSessions.CannotOpen;
                            if (issue != null) throw new IOException(string.Format(Words.Get(issue), distro ?? folder));
                        }
                        return kept && PackedFolder.IsAway(folder) ? default : Read(folder, pinned, had, counted, scan, watch, sort.Key, sort.Descending, token, named);
                    }), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { why = ex.Message; }
                finally { if (_reading == stop) _reading = null; }
            if (token.IsCancellationRequested)
            {
                if (found.Watch != watch) found.Watch?.Dispose();
                return;
            }
            if (found.All == null && why == null)
            {
                string archive = await Task.Run(() => PackedFolder.FileOf(folder));
                if (Tab == tab && tab.Path == folder && _reading == null) Open(archive == null ? null : FileTree.FolderOf(archive), archive == null ? null : FileTree.NameIn(archive), remember: false);
                return;
            }
            if (found.All == null)
            {
                if (Wsl.ReadOnly(folder))
                {
                    _old = true;
                    EndAway();
                    ClearRows(true);
                    None.Say(why);
                    return;
                }
                // The folder on show is gone: on to the next one above it that is there.  (One whose drive is gone waits for that.)
                var away = await Task.Run(() => Away.Of(folder));
                string near = again && away?.Drive != true && !ServerFolder.Is(folder) ? await Task.Run(() => FolderContents.Nearest(folder, null, Directory.Exists)) : folder;
                if (Tab != tab || tab.Path != folder || _reading != null) return;
                if (!Same(near, folder)) { Open(near, remember: false); return; }
                _old = true;
                ClearRows(true);
                _away = away;
                if (away != null) SayAway();
                Pins.Heard(folder, away?.Drive != true);
                if (ServerFolder.Is(folder)) None.Say(CopyStatus.Sentence(why), null, Words.Get("Connect"), () => ServerDialog.Ask(_main, folder, to => Open(to)));
                return;
            }
            _old = false;
            _problem = false;
            EndAway();
            Pins.Heard(folder, true);
            _took = Environment.TickCount - began;
            if (_later.IsEnabled) _later.Interval = Pause;
            _watch = found.Watch;
            _free = found.Free;
            if (had == null) _sizedBy = scan.Tree == null ? null : new WeakReference<FileTree>(scan.Tree);
            if (found.All.Volumes is { } drives)
            {
                LocationButton.NoteLocalDrives(drives);
                if (read) found.All.TakePlaces(PlaceFinder.Held);
            }
            if (read || !again) Labels.Follow(found.All);
            if (again && read && sort == _listedSort && !_sizesCame && _coming == null && _all != null && found.All.Same(_all))
            {
                Tell();
                TakeSizes();
                return;
            }
            var (before, listed, sorted) = (_all, _shown, sort != _listedSort);
            string at = again ? _coming : tab.At;
            (_all, _order, _listed, _listedSort, _sizesCame) = (found.All, found.Order, tab, sort, false);
            ShowColumnsOf(false);
            Choose();
            int item = at == null ? -1 : _all.Find(at), place = item < 0 ? -1 : Array.IndexOf(_shown, item);
            if (item >= 0 || !again) _coming = null;
            if (!again) _leaving = null;
            if (again && read && folder != null) _tree?.Look(folder);
            if (again && read && _live) _columns?.Show(folder, ShowsHidden, Tab.FoldersOnly, renew: true);
            var picked = place < 0 ? new int[0] : new[] { place };
            if (_soon is { } names)
            {
                _soon = null;
                var items = new HashSet<int>(names.Select(name => _all.Find(name)));
                if (place >= 0) picked = Enumerable.Range(0, _shown.Length).Where(i => items.Contains(_shown[i])).ToArray();
            }
            if (again && before != null && place < 0) ListAgain(before, listed, sorted);
            else List(place, place, picked, false, null);
            TakeSizes();
        }

        /// <summary>The sizes of its folders, which came with the list where a scan is open that has them: else they are taken from one that
        /// was saved, or counted where that is wanted.</summary>
        internal async void TakeSizes()
        {
            if (Finds)
            {
                if (FoundMore) _ = Fill();
                return;
            }
            if (SizesAreOld)
            {
                if (_live && _reading == null) _ = Fill();
                return;
            }
            if (_all is { Scanned: false, HasFolders: true, Folder: { } folder } all &&
                (await PlaceFinder.OpenSaved(new[] { folder }, TellSizes) || PlaceFinder.Held(folder).Tree != null))
            {
                if (_all == all && _live && _reading == null) _ = Fill();
                return;
            }
            CountFolders();
        }

        WeakReference<FileTree> _sizedBy;   // the scan the sizes of the folders are from (a list does not keep a scan)

        /// <summary>There is a newer scan than the one the sizes of its folders are from.</summary>
        bool SizesAreOld => !Finds && _sizedBy != null && _all is { Scanned: true, HasFolders: true } && Folder is { } folder &&
            PlaceFinder.Held(folder).Tree is { } now && !(_sizedBy.TryGetTarget(out var then) && then == now);

        /// <summary>The scan the sizes of the folders are from takes in what changed since, where that is quick; the panels then show them.</summary>
        internal async Task RenewSizes()
        {
            if (Finds || Folder is not { } folder || PlaceFinder.Held(folder).Tree is not { } tree) return;
            await PlaceFinder.Renewed(tree, _main.UpdateIfQuick);
            if (!_main.IsClosed) TellSizes();
        }

        // (the other panels can show folders of the same scan)
        void TellSizes() => (_page as CommanderView)?.Scanned();

        CancellationTokenSource _counting;
        string _countIn;    // refreshed by hand here: its folders are counted too
        bool Counts => Tab.Counts || _countIn != null && Same(_countIn, Folder);
        bool _sizesCame;    // the order they are listed in is no longer that of their sizes

        void StopCounting()
        {
            _counting?.Cancel();
            _counting = null;
        }

        /// <summary>Counts folders whose size no scan knows, sharing the drive's workers. Counting continues while their parent is read again.</summary>
        internal async void CountFolders()
        {
            if (_counting != null || !_live || !Counts || _all?.ToCount() is not { Length: > 0 } places) return;
            var stop = _counting = new CancellationTokenSource();
            var token = stop.Token;
            string[] names = Array.ConvertAll(places, _all.Name), paths = Array.ConvertAll(places, _all.Path);
            _all.Counting(places);
            var found = new List<(int At, string Name, long Size)>();
            void Take()
            {
                (int, string, long)[] now;
                lock (found)
                {
                    now = found.ToArray();
                    found.Clear();
                }
                if (now.Length > 0) Known(now);
            }
            void Count()
            {
                int told = Environment.TickCount, remaining = paths.Length;
                CleanupRunner.CountFolders(paths, token, i =>
                {
                    long size = -1;
                    try
                    {
                        if (Core.Scanning.WslSessions.CanRead(paths[i], existingOnly: true) &&
                            CleanupRunner.Measure(paths[i], null, TimeSpan.FromDays(-3650), token) is var all &&
                            (all.Files > 0 || all.Failed == 0 && Directory.Exists(Core.Organize.Organizer.Long(paths[i])))) size = all.Bytes;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
                    lock (found)
                    {
                        found.Add((places[i], names[i], size));
                        if (--remaining > 0 && unchecked((uint)(Environment.TickCount - told)) < 120) return;
                        Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => { if (_counting == stop) Take(); }));
                        told = Environment.TickCount;
                    }
                });
            }
            using (Loading.Begin(_page, Words.Get("Counting folder contents"), report: false, delayBar: true))
                try { await Task.Factory.StartNew(Count, token, TaskCreationOptions.LongRunning, TaskScheduler.Default); }
                catch (OperationCanceledException) { }
            stop.Dispose();
            if (_counting != stop) return;
            Take();   // (this may come before what was sent last: what is not known by now would be counted for ever)
            _counting = null;
            if (Sorting.Key == "size")
            {
                _sizesCame = true;
                await Fill(read: false);
            }
            else CountFolders();   // (one more was made meanwhile)
        }

        void Known((int At, string Name, long Size)[] found)
        {
            foreach (var (at, name, size) in found)
                if ((at < _all.Count && _all.Name(at) == name ? at : _all.Find(name, exact: true)) is var now && now >= 0) _all.Counted(now, size);
            CompareSizes();
            (Files.ItemsSource as LazyRows<PanelRow>)?.Each(row => row.SizeKnown());
            Tell();
        }

        /// <summary>Folder sizes are to be counted, or no longer.</summary>
        internal void CountsChanged()
        {
            StopCounting();
            _countIn = null;
            _ = Fill();
        }

        // Between two reads of a folder that is written to all the time.
        TimeSpan Pause => TimeSpan.FromMilliseconds(Math.Max(150, 4 * _took));

        (FolderContents, int[], FolderWatch, long) Read(string folder, string[] pinned, FolderContents had, FolderContents counted, (FileTree, int) scan, FolderWatch watch, string key, bool descending, CancellationToken token,
            (FolderContents All, int[] Order) named)
        {
            FolderWatch own = null;
            try
            {
                if (had == null)
                {
                    // (watched first: nothing that changes while it is read is missed)
                    if (watch != null) watch.Heard();
                    else if (folder != null && !ServerFolder.Is(folder)) watch = own = FolderWatch.Of(FarFolder.FileOf(folder) is { } file ? FileTree.FolderOf(file) : folder, FolderChanged);
                    had = folder == null ? FolderContents.Drives(pinned, own: true) : new FolderContents(folder, token);
                    had.TakeSizes(scan);
                    if (counted != null) had.TakeCounted(counted);
                }
                long free = folder != null && had.Zip == null && Native.GetDiskFreeSpaceExW(folder, out ulong bytes, out _, out _) ? (long)Math.Min(bytes, long.MaxValue) : -1;
                return (had, had.Order(key, descending, token, named.All, named.Order), watch, free);
            }
            catch
            {
                own?.Dispose();
                throw;
            }
        }

        /// <summary>Told by Windows, on a thread of its own: a folder many files are written to is read again now and then, not for each.</summary>
        void FolderChanged() => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (!_live || _reading != null && _later.IsEnabled) return;
            _later.Interval = Pause;
            _later.Start();
        }));

        /// <summary>Asked for by hand: it is seen that it was done, also where everything is as it was.</summary>
        internal async void ReadAgain()
        {
            if (ServerFolder.Is(Folder) && !ServerFolder.Knows(Folder))
            {
                ServerDialog.Ask(_main, Folder, to => Open(to));
                return;
            }
            (_page as CommanderView)?.RefreshLinux();
            string at = _countIn = Folder;
            var asked = DateTime.Now;
            var sizes = Finds ? Task.CompletedTask : RenewSizes();
            using (Loading.Begin(_page, Words.Get(Finds ? "Finding matching items…" : "Opening the folder…"), report: false))
            {
                if (Finds) await RenewScans();
                Refresh();
                await Task.Delay(400);
                while (_reading != null) await Task.Delay(50);
            }
            // (the sizes of its folders may take longer: they show their own progress, and it is said once they are in)
            // (a scan at work on the drive can hold them up for long: then it is said from when they are, and they follow)
            await Task.WhenAny(sizes, Task.Delay(3000));
            while (_reading != null) await Task.Delay(50);
            while (_counting != null && Folder == at) await Task.Delay(50);
            if (_all == null || Folder != at || !_live) return;
            // (a scan that could not take in the changes: the names are of now, the sizes of the folders are not)
            string said = _notice = !Finds && at != null && _all is { Scanned: true, HasFolders: true } && PlaceFinder.Held(at).Tree is { } tree && tree.ScannedAt < asked
                ? Words.Get("Checked again.") + " " + string.Format(Words.Get("Using scan from {0}"), Format.Moment(tree.ScannedAt))
                : Words.Get("Checked again. The list is up to date.");
            Tell();
            await Task.Delay(2500);
            if (_notice != said) return;
            _notice = null;
            Tell();
        }
        string _notice;     // said instead of what is in the list, until something is picked or it was long enough to read

        internal void Refresh()
        {
            _all?.CountAgain(null);
            _ = Fill();
            ShowTree(again: true);
            if (_columns != null && _live) _columns.Show(Folder, ShowsHidden, Tab.FoldersOnly, again: true);
        }

        /// <summary>Whether there is something of this name in the folder on show, listed or hidden.</summary>
        internal bool Has(string name) => !Finds && _all?.Find(name) >= 0;

        string _coming;
        string[] _soon;

        /// <summary>The folder that is being opened comes with these picked, not only the one it goes to.</summary>
        /// <summary>For what is to come into the folder on show: told its names once it is there, it is picked at the next reading, unless another
        /// folder was opened or something else picked meanwhile.</summary>
        internal Action<List<string>> Awaits()
        {
            var was = (Folder, Files.PickedCount, Focused?.Key);
            return names =>
            {
                if (Finds || !was.Equals((Folder, Files.PickedCount, Focused?.Key))) return;
                (_coming, _soon) = (names[0], names.Count > 1 ? names.ToArray() : null);
            };
        }

        internal void PickSoon(string[] names) => _soon = _reading != null && names.Length > 1 ? names : null;

        /// <summary>Goes to an item that was just made, or has another name now, as soon as it is listed.</summary>
        internal void GoTo(string name)
        {
            if (Finds) return;   // (it is in the folder, not among what was found)
            _coming = name;
            _ = Fill();
        }

        /// <summary>SpaceTide itself changed these: read at once, also where no watch tells.</summary>
        internal void FilesChanged(IReadOnlyCollection<string> paths)
        {
            if (Finds) { DropGone(paths); return; }
            if (Folder is not { } folder) return;
            if (_all?.Folder != null) _all.CountAgain(paths);
            if (paths.Any(path => Same(path, folder) || Same(FileTree.FolderOf(path), folder) || PathScope.IsUnder(folder, path))) _ = Fill();
            else CountFolders();
        }

        /// <summary>Chooses the items that are listed: hidden ones only if wanted, and what the filter lets through.</summary>
        void Choose()
        {
            _hidden = 0;
            if (_all == null) { _shown = Array.Empty<int>(); ActiveFilters.ShowNone(); return; }
            var filter = string.IsNullOrWhiteSpace(_names.Text) ? null : _names.ReadQuery();
            var colors = _colors != 0 && !_all.Found && _all.Folder != null ? _folderColors ??= Labels.ColorsIn(_all.Folder) : null;
            bool hidden = ShowsHidden;
            var shown = new int[_all.Count];
            int count = 0;
            for (int i = 0; i < shown.Length; i++)
            {
                int at = _order?[i] ?? i;
                if (!hidden && _all.IsHidden(at)) { _hidden++; continue; }
                if (_colors != 0)
                {
                    int color;
                    if (colors == null) color = Labels.Of(_all.Path(at))?.Color ?? 0;
                    else colors.TryGetValue(_all.Name(at), out color);
                    if ((_colors & (1 << color)) == 0) continue;
                }
                if (filter != null)
                {
                    string parent = _all.Found ? FileTree.FolderOf(_all.Path(at)) : _all.Folder ?? (filter.LooksAtPaths ? FolderContents.ParentOf(_all.Path(at)) ?? _all.Path(at) : "");
                    if (!NameSearch.Matches(_all.Name(at), filter, _all.Size(at), _all.Modified(at), parent, _all.IsFolder(at), _all.Attributes(at))) continue;
                }
                shown[count++] = at;
            }
            Array.Resize(ref shown, count);
            _shown = shown;
            if (!_all.Found)
            {
                SearchTime.Search(null);
                if (filter == null && _colors == 0) ActiveFilters.ShowNone();
                else
                {
                    ActiveFilters.Describe(false, false);
                    ActiveFilters.Say(count, _all.Count - _hidden, _names.PatternNotice);
                    ActiveFilters.Show(ClearFilters,
                        (filter == null ? null : ActiveFilterBar.Typed(_names.Text.Trim()), _names.Clear, null),
                        (_colors == 0 ? null : _colorButton.Content.ToString(), () => FilterColors(0), null));
                }
            }
        }

        string _leaving;

        /// <summary>What is picked is deleted or moved away: once it is gone, the next item is picked in its place, for the next key.  Where it
        /// stays after all (a question is answered with no, or it cannot go), nothing is picked in its place later.</summary>
        internal async Task Leaves(Func<Task> work)
        {
            string key = _leaving = Focused?.Key, path = Focused?.Path;
            await work();
            if (path != null && await Task.Run(() => Core.Organize.Organizer.There(Core.Organize.Organizer.Long(path))) && _leaving == key) _leaving = null;
        }

        /// <summary>Lists the same folder once more: it was read again, or other items of it are to be seen.  What was picked stays picked, and the
        /// list stays where it is scrolled to.  From an item that is gone the keyboard goes to the next one, as in Explore.</summary>
        /// <param name="had">What the places of the list were until now, by <paramref name="listed"/>.</param>
        /// <param name="sorted">In another order: the item with the keyboard is brought into sight.</param>
        void ListAgain(FolderContents had, int[] listed, bool sorted = false, bool filtered = false)
        {
            var places = new int[_all.Count];
            for (int i = 0; i < places.Length; i++) places[i] = -1;
            for (int i = 0; i < _shown.Length; i++) places[_shown[i]] = i;
            Dictionary<string, int> all = null;
            int looked = 0;
            int Now(int place)   // -1: gone
            {
                if (place < 0 || place >= listed.Length) return -1;
                int item = listed[place];
                if (had != _all && had.Key(item) is var key && (item >= _all.Count || _all.Key(item) != key))
                    if (++looked <= 8) item = _all.Find(key, exact: true);
                    else if (!(all ??= _all.ByKey()).TryGetValue(key, out item)) item = -1;
                return item < 0 ? -1 : places[item];
            }
            int was = Files.SelectedIndex, place = Now(was);
            var picked = Files.PickedPlaces().Select(Now).Where(now => now >= 0).ToArray();
            Array.Sort(picked);
            bool marking = Files.Marking && picked.Length > 0;
            if (place < 0 && was >= 0 && !filtered)
            {
                bool leaves = _leaving != null && was < listed.Length && had.Key(listed[was]) == _leaving;
                for (int i = was + 1; place < 0 && i < listed.Length; i++) place = Now(i);
                for (int i = was - 1; place < 0 && i >= 0; i--) place = Now(i);
                // (of several some may go first: then it waits for the others)
                if (leaves) _leaving = picked.Length > 0 && place >= 0 ? _all.Key(_shown[place]) : null;
                if (leaves && picked.Length == 0 && place >= 0) picked = new[] { place };
            }
            else if (filtered && picked.Length == 0 && place >= 0) picked = new[] { place };
            List(place, Now(Files.Anchor), picked, marking, place >= 0 && (sorted || filtered) ? null : filtered ? 0 : GridColumns.ScrollOf(Files)?.VerticalOffset ?? 0);
        }

        /// <summary>Puts the chosen items into the list.</summary>
        /// <param name="place">The row the keyboard is on.</param>
        /// <param name="scrolled">How far down the list is; null: as far as that row needs it.</param>
        void List(int place, int anchor, int[] picked, bool marking, double? scrolled)
        {
            var (all, shown) = (_all, _shown);
            bool keys = Files.IsKeyboardFocusWithin;
            if (keys) Files.Focus();   // (its rows are made anew)
            var before = Files.ItemsSource as LazyRows<PanelRow>;
            CompareSizes();
            var tab = Tab;
            Files.Renew(new LazyRows<PanelRow>(shown.Length, i => new PanelRow(all, shown[i], i, tab), row => row.Place), place, anchor, picked, marking);
            before?.LetGo();
            _widths.ContentChanged(scrolled != null);
            if (scrolled is { } offset) GridColumns.ScrollOf(Files)?.ScrollToVerticalOffset(offset);
            else if (place >= 0) V.ToTop(Files, place, stay: true);
            else GridColumns.ScrollOf(Files)?.ScrollToTop();   // (a folder that is read at once would be shown from where the one before was scrolled to)
            if (keys) Files.KeysToRow(scrolled == null);
            string problem = _names.Text.Length == 0 ? null : _names.PatternProblem;
            if (shown.Length > 0) None.Say(null);
            else if (all?.Found == true) SayNothing();
            else if (all?.Count > _hidden) None.Show(true, problem);
            else None.Say(Words.Get("This folder is empty."));
            Tell();
        }

        void Refilter()
        {
            if (_all == null) return;
            var listed = _shown;
            Choose();
            ListAgain(_all, listed, filtered: true);
        }

        /// <summary>What the line under the list says.</summary>
        void Tell()
        {
            if (_all == null)
            {
                _notice = null;
                Status.Text = SizeNow.Text = FreeNow.Text = SearchTime.Text = "";
                HiddenNow.Visibility = StopNow.Visibility = Visibility.Collapsed;
                Picked?.Invoke(this);
                return;
            }
            _columns?.Mark(PickedFile);
            int picked = Files.PickedCount, folders = 0;
            long bytes = 0;
            bool more = false;
            void Count(int at)
            {
                if (_all.IsFolder(at)) folders++;
                if (_all.Size(at) is var size && size >= 0) bytes += size;
                else more = true;
            }
            if (picked > 0) foreach (int place in Files.PickedPlaces(false)) Count(_shown[place]);
            else foreach (int at in _shown) Count(at);
            if (_all.Found && picked == 0)
            {
                _matchSummary = ToolList.Matches(_shown.Length - folders, folders);
                // A folder may include another result, so only total independent files.
                if (folders == 0 && !more && _shown.Length > 0) _matchSummary += ", " + Format.Bytes(bytes);
            }
            Status.Text = _notice is { } said ? said : picked > 0 ? string.Format(Words.Get("{0} of {1} selected"), picked.ToString("N0"), _shown.Length.ToString("N0")) : _all.Found ? _said ?? "" : _all.Places ? _shown.Any(at => _all.Used(at) == 0) ? string.Format(Words.Get("{0} locations"), _shown.Length.ToString("N0")) : ToolList.Say(_shown.Length, "1 drive", "{0} drives") : ToolList.Items(_shown.Length, folders);
            // (a folder that was found and what was found in it would count twice)
            SizeNow.Text = _all.Places || _all.Found && picked == 0 || more && bytes == 0 ? "" : more ? string.Format(Words.Get("{0} and more"), Format.Bytes(bytes)) : Format.Bytes(bytes);
            FreeNow.Text = _free < 0 ? "" : string.Format(Words.Get("{0} free"), Format.Bytes(_free));
            HiddenNow.Visibility = _hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
            HiddenNow.Content = string.Format(Words.Get("{0} hidden"), _hidden.ToString("N0"));
            ShowFound();
            Picked?.Invoke(this);
        }

        internal bool ShowsHidden => Tab.Hidden;

        internal void ShowHidden(bool shown)
        {
            Tab.Hidden = shown;
            Relist();
            Moved?.Invoke(this);
        }

        void Hidden_Click(object sender, RoutedEventArgs e) => ShowHidden(true);

        /// <summary>The same items in rows made anew: hidden ones are to be listed or not, or their colors changed.  Nothing is read for it.</summary>
        internal void Relist()
        {
            _folderColors = null;
            ShowTree(again: true);
            if (_columns != null && _live) _columns.Show(Folder, ShowsHidden, Tab.FoldersOnly, again: true);
            if (_all == null) return;
            var listed = _shown;
            Choose();
            ListAgain(_all, listed);
        }

        internal bool HasRows => _shown.Length > 0;
        internal (FolderContents All, int[] Shown, string Location) ForExport => (_all, _shown, Folder ?? ListName);

        /// <summary>What is listed, in its order, as a CSV file.</summary>
        internal async void SaveList()
        {
            var (all, shown) = (_all, _shown);
            if (all == null) return;
            await ExploreView.SaveText(_main, ListName, Words.Get("Exporting the list to CSV"),
                (path, stop) => Export.WritePanel(all, shown, path, stop));
        }

        /// <summary>What is listed, in its order, on paper.</summary>
        internal void PrintList()
        {
            var (all, shown) = (_all, _shown);
            if (all == null || shown.Length == 0) return;
            ListPaper.Print(_main, _page, ListName, all.Folder, PaperNote, PaperHeads, shown.Length, PaperLines(all, shown, Tab));
        }

        string PaperNote => string.Join(", ", new[] { Status.Text, SizeNow.Text, DateTime.Now.ToString("g") }.Where(part => !string.IsNullOrEmpty(part)));
        string[] PaperHeads => new[] { Words.Get("Name"), Words.Get("Size"), Words.Get(_all?.Found == true ? "Location" : "Type"), Words.Get("Last change") };
        static Func<int, string[]> PaperLines(FolderContents all, int[] shown, PanelTab tab) => i =>
        {
            var row = new PanelRow(all, shown[i], i, tab);
            return new[] { row.Name, row.Size, all.Found ? row.Where : row.Type, Format.Date(all.Modified(shown[i])) };
        };

#if TESTS
        internal ListPaper PaperForTest(Size page) => new ListPaper(ListName, _all.Folder, PaperNote, PaperHeads, _shown.Length, PaperLines(_all, _shown, Tab), page);
#endif

        // ------------------------------------------------------------------ the filter

        /// <summary>The box that filters the names, over the list as on every page; closed it filters nothing.  What a search found can be filtered as well,
        /// and the search is back in its place afterwards.</summary>
        internal void Filter(bool open, bool stay = false)
        {
            if (open)
            {
                PutBox(_names);
                _names.Focus();
                _names.SelectAll();
            }
            else
            {
                bool keys = _names.IsKeyboardFocusWithin;
                ClearFilters();
                PutBox(Finds ? _search : null);
                if (keys || !stay) ToList();
            }
        }

        void Files_TextInput(object sender, TextCompositionEventArgs e)
        {
            if (!Tab.Typing || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return;
            e.Handled = true;
            Filter(true);
            _names.Text = e.Text;
            _names.CaretIndex = e.Text.Length;
        }

        // ------------------------------------------------------------------ what is picked, and opening it

        PanelRow Focused => Files.SelectedItem as PanelRow;

        /// <summary>It shows a folder, and not that this one could not be opened.</summary>
        internal bool Opens => Folder != null && _all != null && !_problem && !Finds;

        internal int PickedCount => Files.PickedCount;
        internal IEnumerable<PanelRow> PickedRows() => Files.PickedPlaces(false).Select(place => new PanelRow(_all, _shown[place], place, Tab));
        /// <summary>What is picked takes this much, as the line under the list says it.</summary>
        internal string SizeSaid => SizeNow.Text;

        /// <summary>What is in the folder on show, in words; null until it was read, and with a filter, which shows a part of it.</summary>
        internal string Contents => _all == null || _all.Found || _colors != 0 || !string.IsNullOrWhiteSpace(_names.Text) ? null : ToolList.Items(_shown.Length, _shown.Count(_all.IsFolder)) + (SizeNow.Text.Length > 0 ? ", " + SizeNow.Text : "");

        /// <summary>What a map of the picked items is drawn from, or of all that is listed.</summary>
        internal Func<CancellationToken, (FileTree, int)> Mapped(bool picked)
        {
            if (_all == null || _all.Places || _all.Found && !picked) return null;
            if (!picked && PlaceFinder.Held(_all.Folder) is { Tree: not null } held) return _ => held;
            var (all, places) = (_all, picked ? Files.PickedPlaces(false).Select(place => _shown[place]).ToArray() : _shown);
            return token => all.Drawn(places, token) is { } tree ? (tree, tree.Root) : (null, -1);
        }

        /// <summary>The paths of what is picked, in the order of the list.</summary>
        internal string[] PickedPaths()
        {
            var paths = new string[Files.PickedCount];
            int count = 0;
            foreach (int place in Files.PickedPlaces(false)) paths[count++] = _all.Path(_shown[place]);
            return paths;
        }

        /// <summary>The one item picked; null for none or several.</summary>
        internal PanelRow One => Files.PickedCount != 1 ? null : Files.PickedPlaces(false).First() is int place ? new PanelRow(_all, _shown[place], place, Tab) : null;

        internal int PickedFolders => Files.PickedPlaces(false).Count(place => _all.IsFolder(_shown[place]));

        /// <summary>The keyboard goes to the list.</summary>
        internal void ToList()
        {
            if (!Files.IsVisible && IsVisible)   // (just added: its list is there with the next layout)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (Files.IsVisible && Active) ToList(); }));
                return;
            }
            int place = Files.SelectedIndex;
            if (place >= 0 && Files.ItemContainerGenerator.ContainerFromIndex(place) is UIElement row) row.Focus();
            else Files.Focus();
        }

        internal bool ListHasKeys => Files.IsKeyboardFocusWithin;

        internal void OpenPicked(bool newTab = false)
        {
            if (Files.PickedCount == 0) return;
            KeepWords();
            if (One is { } folder && OpensHere(folder)) { Open(folder.Path, newTab: newTab); return; }
            var rows = Files.PickedPlaces(false).Take(ExploreView.MostOpened + 1).Select(place => new PanelRow(_all, _shown[place], place, Tab)).ToList();
            if (rows.Count > ExploreView.MostOpened)
            {
                _main.Toast(string.Format(Words.Get("Select up to {0} items to open them at once."), ExploreView.MostOpened));
                return;
            }
            foreach (var row in rows)
                if (row.IsFolder) Add(row.Path, go: false);
                else OpenFile(row.Path);
        }

        /// <summary>What is listed is in an archive: it can be looked at and copied out of it.</summary>
        internal bool InZip => _all?.Zip != null;
        internal bool OnServer => _all?.Zip is ServerFolder;

        /// <summary>Opens a file from the folder columns, an archive as the list does.</summary>
        internal void OpenStep(string path)
        {
            if (!InZip && PackedFolder.Is(path)) Open(path);
            else OpenFile(path);
        }

        void OpenFile(string path)
        {
            if (InZip) ZipOut.Open(_main, _page, path);
            else if (DiscImage.Is(path)) OpenDisc(path);
            else Actions.Open(path);
        }

        // An ISO file becomes a drive, and that opens here.
        async void OpenDisc(string path)
        {
            using var busy = Loading.Begin(this, string.Format(Words.Get("Opening {0}"), FileTree.NameIn(path)), report: false, delayBar: true);
            string from = Folder, drive = null, why = null;
            try { drive = await Task.Run(() => DiscImage.Mount(path)); }
            catch (IOException ex) { why = ex.Message; }
            if (_main.IsClosed) return;
            if (why != null) _main.Toast(string.Format(Words.Get("Could not open {0}"), FileTree.NameIn(path)) + ": " + why, kind: NoteKind.Problem);
            else if (drive == null) Actions.Open(path);
            else if (Folder == from) Open(drive);
        }

        /// <summary>A folder, or an archive, which opens like one.</summary>
        bool OpensHere(PanelRow row) => row.IsFolder || !InZip && PackedFolder.Is(row.Path);

        string _pressedOn;     // the item under the last click, or the first of a double click

        void Files_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ListSelection.DoubleClicked(Files, e) is not PanelRow row) return;
            e.Handled = true;
            if (Settings.Current.CommanderOneClick && row.Path != _pressedOn) return;    // (the first click opened a folder: this one is not for what it holds there)
            KeepWords();
            if (OpensHere(row)) Open(row.Path);
            else OpenFile(row.Path);
        }

        // (the wheel pressed on a folder: a tab of its own, as in a web browser)
        void Files_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Middle || ListSelection.ItemAt(Files, e)?.Content is not PanelRow row || !OpensHere(row)) return;
            e.Handled = true;
            Add(row.Path, go: false);
        }

        void Files_KeyDown(object sender, KeyEventArgs e)
        {
            var act = e.Key == Key.Delete && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift ? Keyboard.Modifiers == ModifierKeys.None ? ItemMenu.Act.Recycle : ItemMenu.Act.Erase : ItemMenu.ActOf(e);
            if (act != ItemMenu.Act.None)
            {
                // (held down it deletes once, not the next items too)
                e.Handled = act is ItemMenu.Act.Recycle or ItemMenu.Act.Erase && e.Held() || Act?.Invoke(act) == true;
                return;
            }
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            switch (e.Key)
            {
                case Key.Enter: OpenPicked(); break;
                case Key.Back when Folder != null || Finds: Up(); break;
                case Key.Left or Key.Right when Files.Tiles == null && e.Key == Reading.Along(Key.Left) && (Folder != null || Finds): Up(); break;
                case Key.Left or Key.Right when Files.Tiles == null && e.Key == Reading.Along(Key.Right) && One is { IsFolder: true } folder: Open(folder.Path); break;
                case Key.Escape when Top.Box == _names: Filter(false); break;
                case Key.Escape when Searches: Search(false); break;
                default: return;
            }
            e.Handled = true;
        }

        void Files_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            // (beside the rows it is the menu of the folder)
            if (ListSelection.ItemAt(Files, e) == null && e.CursorTop >= 0) Files.Pick(Enumerable.Empty<int>());
            Files.ContextMenu = MenuOf(this);
        }

        internal void PickAll() { if (_shown.Length > 0) Files.Pick(0, _shown.Length - 1); }
        /// <summary>Picks what the other panel does not have, or has otherwise.  How many these are.</summary>
        internal int PickOthers(FilePanel than)
        {
            var differs = _all.Differs(than._all);
            var places = Enumerable.Range(0, _shown.Length).Where(place => differs[_shown[place]]).ToList();
            Files.Pick(places);
            return places.Count;
        }

        internal void Invert() => Files.Invert();
        internal void MarkOn() => Files.MarkOn();
    }
}
