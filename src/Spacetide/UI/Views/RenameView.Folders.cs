using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The Rename page: the folders that were added, as headings over the names that came with them, and the choice of what in
    // each gets new names: the folder itself, the files in it, the folders in it.
    public partial class RenameView
    {
        /// <summary>What the heading of an added folder says; the one over names added one by one has no choice.</summary>
        sealed class FolderHead
        {
            public int Number { get; internal set; }
            public string Path { get; internal set; }
            public string Name { get; internal set; }
            public string Place { get; internal set; }
            public string Use { get; internal set; }
            public string UseName { get; internal set; }
            public string Names { get; internal set; }
            public string Tip => Path == null ? Names : Path + Environment.NewLine + Names;
            public string NamesInk { get; internal set; }
            public ItemSymbol Icon => Path == null ? null : IconOf(Path, true);
        }

        /// <summary>A folder in the colour it has in Explore and in the other lists, where the open scan holds it.</summary>
        static ItemSymbol IconOf(string path, bool folder)
        {
            var tree = folder ? AppState.I.Tree : null;
            int node = tree?.FindByPath(path) ?? -1;
            return node >= 0 ? ItemSymbol.For(tree, node, path) : ItemSymbol.ForPath(path, folder);
        }

        // The picker can bring thousands of folders. Format only the headings that come
        // into view. While a filter runs the old rows still refer to the previous list.
        Dictionary<int, FolderHead[]> _heads;
        RenameList _headList;
        int[] _headView, _headCounts;
        HashSet<int> _headBare;   // (without names, and found by the filter)

        FolderHead[] HeadsAt(int place)
        {
            if (_heads == null) return null;
            if (_heads.TryGetValue(place, out var heads)) return heads;
            var list = _headList;
            int count = _headView?.Length ?? list.Count;
            bool filtered = _headView != null;
            if (place > count || filtered && place == count && _headBare == null) return null;

            // Rows are in added order. An empty folder stands over the next name or,
            // after the last name, below it. A filter leaves those whose own names it finds.
            int Number(int row) => list.AddedWith[_headView?[row] ?? row];
            var has = list.NamesByFolder();
            int first = place > 0 ? Number(place - 1) + 1 : has[0] > 0 ? 0 : 1;
            int last = place == count ? list.Added.Length : Number(place);
            if (last < first) return null;
            var stay = new List<FolderHead>(filtered && _headBare == null ? 1 : last - first + 1);
            for (int n = filtered && _headBare == null ? last : first; n <= last; n++)
                if (!filtered || n == last && place < count || _headBare?.Contains(n) == true) stay.Add(HeadOf(n, _headCounts[n], has[n]));
            return _heads[place] = stay.Count == 0 ? null : stay.ToArray();
        }

        void MakeHeads()
        {
            bool tall = false;
            if (_list.Added.Length == 0 || _list.IsSorted || _done != null)
            {
                _heads = null;
                _headList = _saidFor = null;
                _headView = _headCounts = null;
                _headBare = null;
            }
            else
            {
                _heads = new Dictionary<int, FolderHead[]>();
                _headList = _list;
                _headView = _view;
                _headBare = _view != null && _only == Only.All ? _bare : null;
                var has = _list.NamesByFolder();
                _loose = has[0] > 0;
                _headCounts = _list.NamesByFolder(_view);
                // Scroll by row unless more than five headings share a row.
                tall = _headBare?.Count > 5;
                if (_view == null)
                    for (int n = 1, together = 0; n < has.Length; n++)
                    {
                        if (++together > 5) { tall = true; break; }
                        if (has[n] > 0) together = 0;
                    }
            }
            SayWithin();
            VirtualizingPanel.SetScrollUnit(List, tall ? ScrollUnit.Pixel : ScrollUnit.Item);
        }

        RenameList _withinFor;
        string _within;

        // In a list without headings the folder all names are in is said once, over the column of folders.
        void SayWithin()
        {
            var of = _heads == null ? _list : null;
            if (ReferenceEquals(_withinFor, of)) return;
            _withinFor = of;
            _within = of == null ? null : Organizer.CommonFolder(of.Folders.Select(f => f.Path));
            if (_within != null && of.Folders.Any(f => f.Path.Length <= _within.Length + 1)) _within = Path.GetDirectoryName(_within);
            if (_within?.Length <= 3) _within = null;
            FolderColumn.Header = _within == null ? Words.Get("Folder")
                : string.Format(Words.Get("Folder in {0}"), _within.Length <= 28 ? _within : "…\\" + Path.GetFileName(_within));
            _sort.UpdateHeaders();
            _fitted = -1;   // the header may need more room, or less
        }

        string Below(string folder) => _within != null && folder.Length > _within.Length ? folder.Substring(_within.Length).TrimStart('\\') : folder;

        bool _loose;   // names added one by one are among them
        RenameList _saidFor;
        bool _said;

        /// <summary>Every name stands right in the folder its heading names: a column of folders would say nothing more. Asked once per list, not with every key.</summary>
        bool HeadsSayFolders()
        {
            if (!ReferenceEquals(_saidFor, _list)) (_saidFor, _said) = (_list, SaysFolders());
            return _said;
        }

        bool SaysFolders()
        {
            if (_loose) return false;
            var said = new HashSet<string>(_list.Added.Length, StringComparer.OrdinalIgnoreCase);
            foreach (var added in _list.Added) said.Add(added.Path);
            // A list of files usually needs no parent paths. A folder's own name sits in its parent.
            if (_list.Folders.All(folder => said.Contains(folder.Path))) return true;
            foreach (var added in _list.Added) said.Add(Path.GetDirectoryName(added.Path));
            return _list.Folders.All(folder => said.Contains(folder.Path));
        }

        /// <summary>What the heading of an added folder is called; 0: that over the names added one by one.</summary>
        static string HeadingOf(RenameList list, int number)
        {
            if (number == 0) return Words.Get("Added one by one");
            string path = list.Added[number - 1].Path, name = FileTree.NameIn(path);
            return name.Length > 0 ? name : LocationButton.DriveName(path);
        }

        FolderHead HeadOf(int number, int shown, int has)
        {
            string called = HeadingOf(_headList, number);
            if (number == 0) return new FolderHead { Name = called, Names = Names(shown, has), NamesInk = "Text2" };
            var added = _headList.Added[number - 1];
            string name = FileTree.NameIn(added.Path), use = Said(added.Use);
            bool nothing = has == 0 && added.Brought == 0 && added.Use != FolderUse.None;
            return new FolderHead
            {
                Number = number, Path = added.Path, Name = called, Use = use,
                Place = name.Length > 0 && Path.GetDirectoryName(added.Path) is string above ? string.Format(Words.Get("in {0}"), above) : "",
                UseName = string.Format(Words.Get("What gets renamed in {0}"), called) + ": " + use,
                Names = nothing ? Words.Get("Nothing inside to add") : Names(shown, _headView != null && has > 0 ? has : Math.Max(has, added.Brought)),
                NamesInk = nothing ? "Warning" : "Text2",
            };
        }

        static string Names(int count, int of) => count < of ? string.Format(Words.Get("{0} of {1} names"), count.ToString("N0"), of.ToString("N0"))
            : count == 1 ? Words.Get("1 name") : string.Format(Words.Get("{0} names"), count.ToString("N0"));

        internal static string Said(FolderUse use)
        {
            bool itself = (use & FolderUse.Self) != 0, deep = (use & FolderUse.Deep) != 0;
            return Words.Get((use & (FolderUse.Files | FolderUse.Folders)) switch
            {
                FolderUse.None => itself ? "The folder itself" : "Nothing",
                FolderUse.Files => itself ? deep ? "The folder itself and all files inside" : "The folder itself and files inside" : deep ? "Files inside, with subfolders" : "Files inside",
                FolderUse.Folders => itself ? deep ? "The folder itself and all folders inside" : "The folder itself and folders inside" : deep ? "Folders inside, with subfolders" : "Folders inside",
                _ => itself ? deep ? "The folder itself and everything inside" : "The folder itself, files and folders inside" : deep ? "Everything inside" : "Files and folders inside",
            });
        }

        // ------------------------------------------------------------------ what is done with a heading

        void FolderUse_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is FolderHead head && !_running) ShowUses(head.Number, head.Path, (FrameworkElement)sender);
        }

        // a heading is no name: the names picked stay picked
        void FolderHead_Press(object sender, MouseButtonEventArgs e) => e.Handled = true;

        void FolderHead_RightClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_running || ((FrameworkElement)sender).DataContext is not FolderHead { Path: string path } head) return;
            var menu = new ContextMenu { PlacementTarget = List, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
            var page = new PageMenu(menu.Items);
            page.Add(Words.Get("Remove from list"), () => RemoveFolder(head.Number, path), "IcClose", tip: Words.Get("Takes this folder and its names off the list. Nothing on the disk changes."));
            page.Add(Words.Get("Open in File Explorer"), () => Actions.ShowInExplorer(path), "IcFolderOpen");
            if (ScanSet.IsDriveRoot(path)) DriveNameDialog.AddItem(page, _main, path);
            PathCopy.Add(menu, List, () => new[] { path }, shortcuts: false, canIgnore: false);
            menu.IsOpen = true;
        }

        ContextMenu FoldersMenu()
        {
            var menu = new ContextMenu();
            var page = new PageMenu(menu.Items);
            for (int number = 1; number <= _list.Added.Length; number++)
            {
                int which = number;
                var added = _list.Added[number - 1];
                page.Add(LocationButton.DriveName(added.Path), () => ShowUses(which, added.Path, FoldersBtn), keys: Said(added.Use), tip: Words.Get("Choose what gets renamed in this folder"));
            }
            return menu;
        }

        // A heading or its menu can still be on screen after the list changed.
        bool SameFolder(int number, string path) => number > 0 && number <= _list.Added.Length &&
            string.Equals(_list.Added[number - 1].Path, path, StringComparison.OrdinalIgnoreCase);

        void RemoveFolder(int number, string path)
        {
            if (_running || !SameFolder(number, path)) return;
            var at = _list;
            Change((list, ct) => ReferenceEquals(list, at) ? list.WithoutFolders(n => n == number, ct) : list, sorted: true);
        }

        /// <summary>Another choice for added folders. Only what one brings in now and did not before is added, so names taken off by hand stay off.</summary>
        void Use(FolderUse use, params int[] numbers)
        {
            var protect = Protect();
            var read = new PreviewRead();
            var at = _list;
            var held = numbers.Select(number => HeldScan(at.Added[number - 1].Path)).ToArray();
            var versions = Array.ConvertAll(held, scan => scan.Tree?.Version ?? 0);
            Change((list, ct) =>
            {
                if (!ReferenceEquals(list, at)) return list;
                list = list.AsAdded();
                for (int k = 0; k < numbers.Length; k++) list = Chosen(list, numbers[k], UseIn(list.Added[numbers[k] - 1], use), held[k].Tree, held[k].Node, versions[k], protect, ct, read.Progress);
                return list;
            }, read: read);
        }

        // A drive stands for what is in it. A choice that names only the folder itself leaves it as it is.
        static FolderUse UseIn(AddedFolder added, FolderUse use) =>
            !ScanSet.IsDriveRoot(added.Path) ? use : use == FolderUse.Self ? added.Use : use & ~FolderUse.Self;

        static RenameList Chosen(RenameList list, int number, FolderUse use, FileTree scan, int node, int version, (Func<string, string> Files, Func<string, string> Folders) protect,
            CancellationToken ct, RenameList.ImportProgress progress)
        {
            var before = list.Added[number - 1];
            if (before.Use == use) return list;
            var now = new AddedFolder(before.Path, use);
            bool Comes(bool directory, int depth) => now.Takes(directory, depth) && !before.Takes(directory, depth);
            list = list.Choose(number, use, ct);
            int start = list.Count;
            if ((use & ~before.Use & FolderUse.Self) != 0)
                list = Added(list, new[] { now.Path }, Array.Empty<string>(), false, protect.Files, ct, allowDirectories: true, protectDirectory: protect.Folders);
            if (!(Comes(false, 1) || Comes(true, 1) || Comes(false, 2) || Comes(true, 2))) { }
            else if (scan != null) list = InScan(list, scan, node, version, Comes, protect, ct, progress);
            else
            {
                int top = RenameList.Levels(now.Path);
                var picks = new List<FolderPicks>();
                foreach (var folder in RenameList.ReadWhole(now.Path, (use & FolderUse.Deep) != 0, protect.Files, ct))
                {
                    int depth = RenameList.Levels(folder.Path) - top + 1;
                    var inside = Comes(true, depth) && folder.Entries != null
                        ? Enumerable.Range(0, folder.Entries.Count).Where(i => folder.Entries[i].IsFolder).ToArray() : null;
                    picks.Add(new FolderPicks { Read = folder, AllFiles = Comes(false, depth), Entries = inside });
                }
                list = Added(list, Array.Empty<string>(), picks, null, protect.Files, ct, protect.Folders, progress);
            }
            return list.AddedWithFolders(start, new[] { now }, ct);
        }

        // ------------------------------------------------------------------ the card of the choice

        MenuPopup _uses;
        Action _usesChanged;

        /// <summary>The first few of what is in a folder, and how many.</summary>
        sealed class Inside
        {
            readonly List<string> _files = new List<string>(), _folders = new List<string>();
            internal int Files, Folders, Below = -1;   // (below: the files in its subfolders, where a scan knows them)

            void Take(string name, bool folder)
            {
                var first = folder ? _folders : _files;
                if (folder) Folders++;
                else Files++;
                int at = first.Count;
                while (at > 0 && Core.Organize.Organizer.LogicalComparer.Instance.Compare(name, first[at - 1]) < 0) at--;
                if (at >= 3) return;
                first.Insert(at, name);
                if (first.Count > 3) first.RemoveAt(3);
            }

            internal static Inside Of(FileTree tree, int node)
            {
                var inside = new Inside();
                foreach (int child in tree.Children(node)) inside.Take(tree.GetName(child), tree.IsDir(child));
                inside.Below = tree.Files[node] - inside.Files;
                return inside;
            }

            internal static Inside Of(string path)
            {
                var inside = new Inside();
                foreach (var entry in new DirectoryInfo(Organizer.Long(path)).EnumerateFileSystemInfos()) inside.Take(entry.Name, (entry.Attributes & FileAttributes.Directory) != 0);
                return inside;
            }

            /// <param name="below">The files in its subfolders that come with it.</param>
            internal string FilesSaid(int below) => Files == 0 ? below > 0 ? string.Format(Words.Get("{0} in subfolders"), ToolList.Items(below, 0)) : Words.Get("No files") : Files == 1 ? _files[0] : string.Format(Words.Get("{0} and {1} more"), _files[0], (Files - 1).ToString("N0"));
            internal string FoldersSaid => Folders == 0 ? Words.Get("No folders") : Folders <= 3 ? string.Join(", ", _folders)
                : string.Format(Words.Get("{0} and {1} more"), string.Join(", ", _folders), (Folders - 3).ToString("N0"));
            internal string BelowSaid => Folders == 0 ? Words.Get("No subfolders") : Below < 0 ? Words.Get("What is inside at every depth")
                : string.Format(Words.Get("{0} in those folders"), ToolList.Items(Below, 0));
        }

        /// <summary>What of this folder gets new names, each part with what it holds. A tick changes the list at once; the card stays for the next.</summary>
        void ShowUses(int number, string path, FrameworkElement under)
        {
            if (_running || !SameFolder(number, path) || ButtonMenu.JustClosed(CardSpot)) return;
            string name = FileTree.NameIn(path);
            bool drive = ScanSet.IsDriveRoot(path);
            if (name.Length == 0) name = LocationButton.DriveName(path);
            var count = V.Text("", "Sub");
            var title = V.Text(string.Format(Words.Get("What gets renamed in {0}"), name), weight: FontWeights.SemiBold);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.Margin = V.Space(right: 20);
            DockPanel.SetDock(count, Dock.Right);
            var card = new StackPanel { Width = 460, Children = { new DockPanel { Margin = V.Space(bottom: 8), Children = { count, title } } } };

            var parts = new List<(FolderUse Part, CheckBox Box, TextBlock Holds)>();
            Inside inside = null;
            void Part(FolderUse part, string text, ItemSymbol icon, string holds, double left)
            {
                var role = V.Text(Words.Get(text), "Sub");
                role.Margin = V.Space(left: 14);
                DockPanel.SetDock(role, Dock.Right);
                var said = V.Text(holds);
                said.TextTrimming = TextTrimming.CharacterEllipsis;
                said.VerticalAlignment = role.VerticalAlignment = VerticalAlignment.Center;
                var box = new CheckBox
                {
                    Style = V.StyleOf("PickCheckRow"), Padding = new Thickness(9, 6, 0, 6), Margin = new Thickness(left, 0, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Content = new DockPanel { Children = { role, new ItemIcon { Symbol = icon, Margin = V.Space(right: 8) }, said } },
                };
                System.Windows.Automation.AutomationProperties.SetName(box, role.Text);
                box.Click += (s, e) =>
                {
                    var use = FolderUse.None;
                    foreach (var one in parts)
                        if (one.Box.IsChecked == true) use |= one.Part;
                    Use(use, number);
                };
                parts.Add((part, box, said));
                card.Children.Add(box);
            }
            var folder = IconOf(path, true);
            Part(FolderUse.Self, "The folder itself", folder, name, 0);
            if (drive) parts[0].Box.Visibility = Visibility.Collapsed;
            double inner = drive ? 0 : 24;
            Part(FolderUse.Files, "Files inside", ItemSymbol.ForPath("a.txt", false), "…", inner);
            Part(FolderUse.Folders, "Folders inside", ItemSymbol.ForPath(Path.Combine(path, "a"), true), "…", inner);
            Part(FolderUse.Deep, "Include subfolders", ItemSymbol.ForPath("a.jpg", false), Words.Get("What is inside at every depth"), inner);

            var all = V.Button(Words.Get("Use for every added folder"), (s, e) => Use(_list.Added[number - 1].Use, Enumerable.Range(1, _list.Added.Length).ToArray()), "Chip");
            var remove = V.Button("", (s, e) => { _uses.IsOpen = false; RemoveFolder(number, path); }, "Chip");
            DockPanel.SetDock(remove, Dock.Right);
            all.HorizontalAlignment = HorizontalAlignment.Left;
            card.Children.Add(new Border { BorderBrush = V.Res("Line"), BorderThickness = new Thickness(0, 1, 0, 0), Margin = V.Space(top: 8), Padding = V.Space(top: 10),
                Child = new DockPanel { Children = { remove, all } } });

            void Update()
            {
                if (!SameFolder(number, path))
                {
                    _uses.IsOpen = false;
                    return;
                }
                var use = _list.Added[number - 1].Use;
                int has = _list.NamesByFolder()[number];
                foreach (var (part, box, _) in parts)
                {
                    box.IsChecked = (use & part) != 0;
                    if (part == FolderUse.Deep) box.IsEnabled = (use & (FolderUse.Files | FolderUse.Folders)) != 0;
                }
                if (inside != null) parts[1].Holds.Text = inside.FilesSaid((use & FolderUse.Deep) == 0 ? 0 : inside.Below >= 0 ? inside.Below : inside.Files == 0 ? FilesOf(number) : 0);
                count.Text = has == 1 ? Words.Get("1 name now") : string.Format(Words.Get("{0} names now"), has.ToString("N0"));
                remove.Content = has == 0 ? Words.Get("Remove from list") : string.Format(Words.Get("Remove folder and {0} from list"), Names(has, has));
                all.Visibility = _list.Added.Any(added => added.Use != UseIn(added, use)) ? Visibility.Visible : Visibility.Hidden;
            }
            if (_uses != null) _uses.IsOpen = false;
            // (the row its button is in may be made anew under the card)
            var corner = under.TranslatePoint(new Point(), ListArea);
            CardSpot.Margin = new Thickness(corner.X, corner.Y, 0, 0);
            CardSpot.Width = under.ActualWidth;
            CardSpot.Height = under.ActualHeight;
            _uses = new MenuPopup
            {
                PlacementTarget = CardSpot, StaysOpen = false, AllowsTransparency = true,
                Child = MenuPopup.Floating(new Plate { Style = V.StyleOf("PopCard"), Child = card }),
            };
            _uses.Closed += (s, e) => _usesChanged = null;
            _uses.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                _uses.IsOpen = false;
                if (!under.Focus()) List.Focus();   // (its row was made anew)
                e.Handled = true;
            };
            _usesChanged = Update;
            Update();
            _uses.IsOpen = true;
            parts[drive ? 1 : 0].Box.Focus();
            FillUses(path, found =>
            {
                inside = found;
                parts[2].Holds.Text = inside.FoldersSaid;
                parts[3].Holds.Text = inside.BelowSaid;
                if (_usesChanged == Update) Update();
            });
        }

        /// <summary>The files in the list that came with this folder.</summary>
        int FilesOf(int number)
        {
            int files = 0;
            for (int i = 0; i < _list.Count; i++)
                if (_list.AddedWith[i] == number && !_list.IsDirectory(i)) files++;
            return files;
        }

        // From the scan on screen where it has the folder, else from the folder itself, off the window's thread.
        static async void FillUses(string path, Action<Inside> show)
        {
            var tree = AppState.I.Tree;
            int node = tree?.FindByPath(path) ?? -1;
            try { show(node >= 0 ? Inside.Of(tree, node) : await Task.Run(() => Inside.Of(path))); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // the list says what could not be read
        }
    }
}
