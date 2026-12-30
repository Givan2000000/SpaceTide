using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Act = Spacetide.UI.Views.ItemMenu.Act;

namespace Spacetide.UI.Views
{
    // What can be done with the files picked and with the folder on show: the menus, the buttons under the panels and the keys.
    internal partial class CommanderView
    {
        // ------------------------------------------------------------------ the page's own menu

        internal async void SavePanels()
        {
            var lists = _shown.Select(panel => panel.ForExport).ToArray();
            if (!lists.Any(list => list.Shown.Length > 0)) return;
            await ExploreView.SaveText(_main, Words.Get("File manager"), Words.Get("Exporting the list to CSV"),
                (path, stop) => Export.WritePanels(lists, path, stop));
        }

        public void FillMenu(PageMenu menu)
        {
            var s = Settings.Current;
            void Switch(string text, bool on, Action turn, string tip = null) => menu.Add(text, () =>
            {
                turn();
                s.Save();
            }, on: on, tip: tip);
            if (s.CommanderDetailsOff) Switch(Words.Get("Preview"), false, () =>
            {
                (s.CommanderDetailsOff, s.CommanderDetails) = (false, true);
                ShowDetails();
            });
            else Looks.Offer(menu);
            if (Pins.All.Count > 0) menu.Add(Words.Get("Pinned folders"), () => Pinned.Show(!s.CommanderPins), on: s.CommanderPins);
            menu.Line();
            Switch(Words.Get("Auto verify"), s.PasteVerify, () => s.PasteVerify = !s.PasteVerify, Words.Get("Compares every copy with the original. Takes longer."));
            menu.Line();
            menu.Add(Words.Get("Settings") + "…", () => _main.OpenSettings("commander"), "IcCog");
        }

        static void OfferHidden(PageMenu menu, FilePanel panel) =>
            menu.Add(Words.Get("Show hidden items"), () => panel.ShowHidden(!panel.ShowsHidden), on: panel.ShowsHidden);

        // ------------------------------------------------------------------ the menu of a list

#if TESTS
        internal ContextMenu MenuForTest(FilePanel panel) => MenuOf(panel);
#endif

        ContextMenu MenuOf(FilePanel panel)
        {
            Use(panel);
            return panel.InZip ? OfZip(panel) : panel.PickedCount > 0 ? OfPicked(panel) : OfFolder(panel);
        }

        // Inside a ZIP file: it is looked at, and files are copied out of it.
        ContextMenu OfZip(FilePanel panel)
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            var paths = panel.PickedPaths();
            panel.AddViewAndSort(m);
            m.Line();
            if (panel.One is { IsFolder: true } folder) AddWays(m, panel, folder.Path);
            else if (panel.One != null) m.Add(Words.Get("Open"), () => panel.OpenPicked(), "IcFile", keys: "Enter");
            if (paths.Length > 0)
            {
                AddTransfers(m, panel);
                m.Line();
                m.Add(Words.Get("Copy"), () => Do(Act.Copy), "IcCopy", keys: "Ctrl+C");
                PathCopy.Add(menu, _main, () => paths, shortcuts: false, canIgnore: false);
                m.Line();
            }
            if (!panel.OnServer) AddUnpack(m, FarFolder.FileOf(panel.Folder));
            else
            {
                m.Add(Words.Get("New folder") + "…", MakeFolder, "IcFolderPlus", keys: "F7");
                m.Add(Words.Get("Paste"), () => Do(Act.Paste), "IcPaste", keys: "Ctrl+V", tip: Words.Get("Copied or cut files go into this folder."), enabled: FilesOut.OffersPaste);
                m.Add(Words.Get("Refresh"), panel.ReadAgain, "IcRefresh", keys: Keyed("F5", "Ctrl+R"));
            }
            m.Add(Words.Get("Select all"), panel.PickAll, "IcCheck", keys: "Ctrl+A");
            return menu;
        }

        void AddUnpack(PageMenu m, string zip) => m.Add(Words.Get("Extract all to a new folder"), async () =>
        {
            string name = FileTree.NameIn(zip);
            try
            {
                var all = await System.Threading.Tasks.Task.Run(() => new FolderContents(zip, default));
                if (all.Count == 0)
                {
                    _main.Toast(Words.Get("No files found."));
                    return;
                }
                await ZipOut.Copy(_main, this, Enumerable.Range(0, all.Count).Select(all.Path).ToArray(), FileTree.FolderOf(zip), PackedFolder.WithoutEnding(name));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _main.Toast(ex.Message, kind: NoteKind.Failure); }
        }, "IcDownload");

        void AddPlace(PageMenu m, string path) => m.Add(Words.Get("Show in Disk usage"), () => _main.TakeFiles("explore", new[] { path }), "IcTreemap");

        // (as the menu of every other list, ItemMenu.For, with what only panels have before it)
        ContextMenu OfPicked(FilePanel panel)
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            var paths = panel.PickedPaths();
            int count = paths.Length;
            bool drives = !panel.HoldsFiles, finds = panel.Finds;
            var one = panel.One;
            string path = one?.Path;
            bool dir = one?.IsFolder == true;
            void Item(string text, Act act, string icon = null, string keys = null, string tip = null, bool enabled = true) => m.Add(text, () => Do(act), icon, keys: keys, tip: tip, enabled: enabled);

            if (finds && one != null) m.Add(Words.Get("Show in its folder"), () => panel.Open(FileTree.FolderOf(path), FileTree.NameIn(path)), "IcFolderOpen");
            panel.AddViewAndSort(m);
            m.Line();
            var extras = ItemMenu.More();
            var more = new PageMenu(extras.Items);
            if (dir) AddWays(m, panel, path, more);
            if (one != null)
            {
                if (!dir && PackedFolder.Is(path))
                {
                    m.Add(Words.Get("Look inside"), () => panel.Open(path), "IcFolderOpen", keys: "Enter");
                    AddUnpack(m, path);
                }
                m.Add(Words.Get("Preview"), () => LargeLook = true, "IcEye", keys: Settings.Current.Keys == KeySet.Windows ? "Space" : null);
                AddPlace(more, path);
                ItemMenu.AddOpening(more, _main, path, dir, primary: m);
            }
            else more.Add(Words.Get("Open in File Explorer"), () => Do(Act.Explorer), "IcOpenExternal");
            more.Line();
            if (!drives) AddTransfers(m, panel);
            m.Line();
            bool linux = Array.Exists(paths, Wsl.ReadOnly);
            string kept = linux ? Words.Get(Wsl.ReadOnlyNote) : one == null || drives ? null : SafetyReasons.Say(Safety.WhyKept(path, dir), Words.Get);
            if (!drives)
            {
                PathCopy.AddFiles(m, _main, () => paths, keys: true);
                if (!linux && one != null && !Shortcut.Is(path))
                    more.Add(Words.Get("Create shortcut") + "…", () =>
                    {
                        string parent = FileTree.FolderOf(path);
                        NewFolderDialog.Ask(_main, parent, panel.Has, name =>
                        {
                            if (finds) panel.Open(parent, name);
                            else panel.GoTo(name);
                        }, shortcut: path);
                    }, "IcLink");
                Item(Words.Get("Cut"), Act.Cut, "IcCut", keys: "Ctrl+X", tip: kept ?? Words.Get("To move to another folder with Ctrl+V, here or in File Explorer."), enabled: kept == null);
                // (into the folder on show, which has no free place to click where its list is full; a folder has its own Paste above)
                if (!dir && !finds) AddPastes(m, panel, more);
            }
            // (of found items it is made beside the first one: they can be from anywhere)
            string beside = finds && count > 0 ? FileTree.FolderOf(paths[0]) : panel.Folder;
            if (!drives && !Wsl.ReadOnly(beside)) more.Add(Words.Get("Make a ZIP file"), () => _ = ZipOut.Make(_main, this, paths, beside,
                ZipOut.ArchiveName(beside, one?.Name, dir)), "IcCompress");
            if (dir && !linux) m.Add(Words.Get("Paste"), () => _ = PasteHere.Clipboard(_main, path), "IcPaste", tip: Words.Get("Copied or cut files go into this folder."), enabled: FilesOut.OffersPaste);
            PathCopy.Add(extras, _main, () => paths, count == 1 ? Words.Get("Copy path") : string.Format(Words.Get("Copy {0} paths"), count.ToString("N0")), canIgnore: false, filesCopied: !drives);
            if (dir) Pins.AddTo(m, _main, path, "Ctrl+D");
            m.Line();
            if (one?.Drive != null) DriveNameDialog.AddItem(m, _main, path, true);
            else if (one != null)
            {
                string keeps = ItemNameDialog.WhyNot(path, dir, one.Entry);
                Item(Words.Get("Rename") + "…", Act.Name, "IcLabel", "F2", keeps, keeps == null);
            }
            if (!drives) Actions.AddDeleteMenu(menu, count, () => Do(Act.Recycle), () => Do(Act.Erase), kept == null, kept);
            LabelMark.AddTo(m, _main, paths, !drives && panel.PickedFolders == count, more);
            m.Line();
            if (!drives)
            {
                ItemMenu.AddTools(m, _main, paths, panel.PickedFolders, () => panel.PickedRows().Where(row => !row.IsFolder).Select(row => row.Path).ToArray(), keys: true);
                PathCopy.AddIgnore(extras, () => paths);
            }
            else if (dir)
            {
                ItemMenu.AddTools(m, _main, paths, 1);
            }
            more.Line();
            if (one != null) PermissionsDialog.AddItem(extras, _main, path, FileStorageMenu.Scanned(paths, out var nodes), nodes?[0] ?? -1);
            else if (FileStorageMenu.Scanned(paths, out var all) is { } scan) more.Add(Words.Get("Permission report for selected items…"), () => PermissionReportDialog.Show(_main, scan, all), "IcShield");
            menu.Items.Add(extras);
            if (one != null) Item(Words.Get("Properties"), Act.Properties, "IcInfo", "Alt+Enter");
            (int X, int Y)? opened = null;
            menu.Opened += (s, e) => opened = ExplorerMenu.Where(menu);
            more.Add(Words.Get("File Explorer menu…"), () => ExplorerMenu.Show(_main, paths, opened), "IcFolderOpen", tip: Words.Get("Show the commands Windows and installed apps provide for this selection."));
            return menu;
        }

        void AddWays(PageMenu m, FilePanel panel, string path, PageMenu alternate = null)
        {
            m.Add(Words.Get("Open"), () => panel.Open(path), "IcFolderOpen", keys: "Enter");
            m = alternate ?? m;
            m.Add(Words.Get("Open in new tab"), () => panel.Add(path), "IcPlus");
            m.Add(Words.Get("Open in new panel"), () => AddPanel(panel, kept: FilePanel.KeptOf(path)), "IcAddChart");
            m.Add(Words.Get("Open in new window"), () => _main.OpenWindow(path), "IcRestore");
            if (Last is { } other) m.Add(Words.Get("Open in the other panel"), () => other.Open(path), "IcColumns");
        }

        /// <summary>The menu of a folder in a panel's tree.</summary>
        /// <param name="more">What else there is for it, put behind the ways to open it.</param>
        ContextMenu OfBranch(FilePanel panel, string path, Action<PageMenu> more = null)
        {
            Use(panel);
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            var extras = ItemMenu.More();
            var other = new PageMenu(extras.Items);
            AddWays(m, panel, path, other);
            menu.Items.Add(extras);
            m.Line();
            more?.Invoke(m);
            if (FarFolder.FileOf(path) != null) return menu;
            AddPlace(other, path);
            ItemMenu.AddOpening(other, _main, path, true);
            m.Line();
            if (!Wsl.ReadOnly(path)) m.Add(Words.Get("Paste"), () => _ = PasteHere.Clipboard(_main, path), "IcPaste", tip: Words.Get("Copied or cut files go into this folder."), enabled: FilesOut.OffersPaste);
            PathCopy.Add(menu, _main, () => new[] { path }, shortcuts: false, canIgnore: false);
            Pins.AddTo(m, _main, path);
            LabelMark.AddTo(m, _main, new[] { path }, !ScanSet.IsDriveRoot(path), other);
            m.Line();
            ItemMenu.AddTools(m, _main, new[] { path }, 1);
            m.Line();
            m.Add(Words.Get("Properties"), () => Actions.ShowProperties(path), "IcInfo");
            return menu;
        }

        /// <summary>The menu of a row in the folder columns, or of the room under the rows: something new is made in the folder of that column.</summary>
        ContextMenu OfStep(FilePanel panel, FolderColumns.Step step, FolderColumns.Column column)
        {
            void Then(string name)
            {
                if (FilePanel.Same(column.Folder, panel.Folder)) panel.GoTo(name);
                else panel.ShowColumns(again: true);
            }
            void Make(PageMenu m)
            {
                if (column.Folder == null || Wsl.ReadOnly(column.Folder) || FarFolder.FileOf(column.Folder) != null) return;
                m.Add(Words.Get("New folder") + "…", () => NewFolderDialog.Ask(_main, column.Folder, column.Has, Then), "IcFolderPlus");
                m.Add(Words.Get("New file") + "…", () => NewFolderDialog.Ask(_main, column.Folder, column.Has, Then, ".txt"), "IcFile");
                if (step == null) m.Add(Words.Get("Paste"), () => _ = PasteHere.Clipboard(_main, column.Folder), "IcPaste", tip: Words.Get("Copied or cut files go into this folder."), enabled: FilesOut.OffersPaste);
                m.Line();
            }
            if (step?.IsFolder == true) return OfBranch(panel, step.Path, Make);
            Use(panel);
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            if (step == null)
            {
                Make(m);
                if (menu.Items.Count > 0) m.Add(Words.Get("Properties"), () => Actions.ShowProperties(column.Folder), "IcInfo");
                return menu;
            }
            string path = step.Path;
            var paths = new[] { path };
            m.Add(Words.Get("Open"), () => panel.OpenStep(path), "IcFile", keys: "Enter");
            m.Line();
            Make(m);
            if (FarFolder.FileOf(path) is { } archive && !FilePanel.Same(archive, path)) return menu;
            var more = m.Sub(Words.Get("More"), "IcMore");
            AddPlace(more, path);
            ItemMenu.AddOpening(more, _main, path, false, hasOpen: true);
            m.Line();
            PathCopy.Add(menu, _main, () => paths, shortcuts: false, canIgnore: false);
            LabelMark.AddTo(m, _main, paths, false, more);
            m.Line();
            ItemMenu.AddTools(m, _main, paths, 0);
            m.Line();
            m.Add(Words.Get("Properties"), () => Actions.ShowProperties(path), "IcInfo");
            return menu;
        }

        /// <summary>A key as the set in use has it.</summary>
        static string Keyed(string windows, string commander) => Settings.Current.Keys == KeySet.Commander ? commander : windows;

        /// <summary>What the folder of a panel is called: with its drive or the folder above it where another panel shows one of the same name.</summary>
        string Called(FilePanel to)
        {
            string name = FilePanel.NameOf(to.Folder), above = to.Folder == null ? null : FolderContents.ParentOf(to.Folder);
            if (above == null) return name;   // (the drives, or one of them)
            var alike = _shown.Where(one => one.Folder != null && !FilePanel.Same(one.Folder, to.Folder) && string.Equals(FilePanel.NameOf(one.Folder), name, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (alike.Length == 0) return name;
            string drive = above;
            while (FolderContents.ParentOf(drive) is { } up) drive = up;
            return alike.Any(one => PathScope.IsUnder(one.Folder, drive)) ? FilePanel.NameOf(above) + "\\" + name : name + " (" + drive.TrimEnd('\\') + ")";
        }

        /// <summary>Copying and moving to the other panel, or to one of the others.</summary>
        void AddTransfers(PageMenu m, FilePanel panel)
        {
            var others = _shown.Where(other => other != panel).ToArray();
            m.Line();
            foreach (bool move in panel.InZip || Wsl.ReadOnly(panel.Folder) ? new[] { false } : new[] { false, true })
            {
                string icon = move ? "IcFolderOpen" : "IcCopy", keys = move ? "Ctrl+Shift+Enter" : "Ctrl+Enter";   // (the menu shows the key of the set in use)
                if (others.Length < 2)
                {
                    var to = others.FirstOrDefault();
                    m.Add(!CanHold(to, panel) ? Words.Get(move ? "Move to…" : "Copy to…") : string.Format(Words.Get(move ? "Move to {0}" : "Copy to {0}"), Named(to)),
                        () => Transfer(move), icon, keys: keys, enabled: to == null || Takes(to, panel) && !(move && to.OnServer));
                    continue;
                }
                var sub = m.Sub(Words.Get(move ? "Move to" : "Copy to"), icon);
                foreach (var to in others)
                    sub.Add(Named(to), () => Transfer(panel, to, move), "IcFolder", keys: to == Other ? keys : null, tip: to.Folder, enabled: Takes(to, panel) && !(move && to.OnServer));
            }

            string Named(FilePanel to) => NameText.Shorter(Called(to), 40).Replace("_", "__");
        }

        void AddPastes(PageMenu m, FilePanel panel, PageMenu more = null)
        {
            if (Wsl.ReadOnly(panel.Folder)) return;
            m.Add(Words.Get("Paste"), () => Do(Act.Paste), "IcPaste", keys: "Ctrl+V", tip: Words.Get("Copied or cut files go into this folder."), enabled: FilesOut.OffersPaste);
            if (FilesOut.OffersContent) (more ?? m).Add(Words.Get("Paste as a file"), () => _ = PasteHere.AsFile(_main, panel.Folder, panel.GoTo), "IcPaste", tip: Words.Get("Makes a file of the copied picture or text."));
        }

        ContextMenu OfFolder(FilePanel panel)
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            panel.AddViewAndSort(m);
            m.Line();
            string folder = panel.Finds ? null : panel.Folder;
            if (folder != null)
            {
                if (!Wsl.ReadOnly(folder))
                {
                    m.Add(Words.Get("New folder") + "…", MakeFolder, "IcFolderPlus", keys: "F7");
                    m.Add(Words.Get("New file") + "…", () => MakeFile(), "IcFile");
                }
                AddPastes(m, panel);
                m.Line();
                var extras = ItemMenu.More();
                var more = new PageMenu(extras.Items);
                AddPlace(more, folder);
                ItemMenu.AddOpening(more, _main, folder, true);
                more.Line();
                PathCopy.Add(extras, _main, () => new[] { folder }, shortcuts: false, canIgnore: false);
                Pins.AddTo(m, _main, folder, "Ctrl+D");
                m.Line();
                ItemMenu.AddTools(m, _main, new[] { folder }, 1);
                menu.Items.Add(extras);
                m.Line();
            }
            if (panel.Searchable && !panel.Searches) m.Add(string.Format(Words.Get("Search {0}"), FilePanel.NameOf(panel.Folder)) + "…", () => panel.Search(true), "IcSearch", keys: "Ctrl+F");
            m.Add(Words.Get("Select all"), panel.PickAll, "IcCheck", keys: "Ctrl+A");
            OfferHidden(m, panel);
            m.Add(Words.Get("Refresh"), panel.ReadAgain, "IcRefresh", keys: Keyed("F5", "Ctrl+R"));
            if (panel.LacksScans) m.Sub(Words.Get("More ways to refresh"), "IcRefresh").AddFullScans(panel.FullScans());
            if (folder == null) return menu;
            m.Line();
            m.Add(Words.Get("Properties"), () => Actions.ShowProperties(folder), "IcInfo");
            return menu;
        }

        // ------------------------------------------------------------------ what the keys, the menus and the buttons do

        /// <summary>False where it is nothing for what is picked.</summary>
        internal bool Do(Act act)
        {
            var panel = _active;
            string folder = panel.Finds ? null : panel.Folder;
            bool files = panel.HoldsFiles;
            var paths = panel.PickedPaths();
            if ((act is Act.Name or Act.Cut or Act.Recycle or Act.Erase or Act.ToRename or Act.ToMove or Act.ToDelete) && Array.Exists(paths, Wsl.ReadOnly))
            {
                _main.Toast(Words.Get(Wsl.ReadOnlyNote));
                return true;
            }
            if (panel.InZip && act != Act.CopyPath && !(act == Act.Paste && panel.OnServer))
            {
                if (act != Act.Copy) _main.Toast(Words.Get("Copy the files to a drive to change them."));
                else if (paths.Length > 0) ZipOut.Offer(_main, this, paths);
                return true;
            }
            if (act == Act.Paste)
            {
                // (into the folder on show, as in File Explorer; into one that is picked by its menu)
                if (folder != null) _ = PasteHere.Clipboard(_main, folder);
                else if (FilesOut.Offered || !_main.GoToCopied()) _main.Toast(Words.Get("Choose a folder to paste into."));
                return true;
            }
            if (act == Act.CopyPath && paths.Length == 0 && folder != null)
            {
                Actions.CopyPath(PathCopy.Format(new[] { folder }, PathCopy.Form.Quoted), _main);
                return true;
            }
            if (act == Act.Pin && paths.Length == 0 && folder != null)
            {
                Pins.Toggle(_main, folder);
                return true;
            }
            var one = panel.One;
            if (paths.Length == 0) return false;
            if (act is Act.Name or Act.Recycle or Act.Erase) LetGo();
            switch (act)
            {
                case Act.Name when one?.Drive != null:
                    if (DriveLabel.CanChange(one.Path)) DriveNameDialog.Ask(_main, one.Path);
                    break;
                case Act.Name when one != null:   // (in This PC a pinned folder)
                    if (ItemNameDialog.WhyNot(one.Path, one.IsFolder, one.Entry) is string kept) _main.Toast(kept);
                    else ItemNameDialog.Ask(_main, one.Path, one.IsFolder, name => panel.Renamed(one.Path, name));
                    break;
                case Act.Copy when files: Actions.CopyFiles(paths, _main); break;
                case Act.CopyPath: Actions.CopyPath(PathCopy.Format(paths, PathCopy.Form.Quoted), _main); break;
                case Act.Cut when files:
                    if (panel.PickedRows().Select(row => Safety.WhyKept(row.Path, row.IsFolder)).FirstOrDefault(why => why != null) is string stays) _main.Toast(SafetyReasons.Say(stays, Words.Get));
                    else Actions.CopyFiles(paths, _main, cut: true);
                    break;
                case Act.Properties when one != null: Actions.ShowProperties(one.Path); break;
                case Act.Pin when one?.IsFolder == true: Pins.Toggle(_main, one.Path); break;
                case Act.Recycle or Act.Erase when files:
                    _ = panel.Leaves(() => _main.GetView<DeleteFilesView>("delete").Remove(Page, paths, act == Act.Erase));
                    break;
                case Act.ToRename when one is { IsFolder: true } && files: _main.RenameFolder(one.Path); break;
                case Act.Name or Act.ToRename when files: _main.TakeFiles("rename", paths); break;
                case Act.ToCopy or Act.ToMove when files: _main.TakeFiles("copy", paths, move: act == Act.ToMove); break;
                case Act.ToDelete when files: _main.TakeFiles("delete", paths); break;
                case Act.Explorer when one?.IsFolder == true: Actions.OpenFolder(one.Path); break;
                case Act.Explorer: Actions.ShowInExplorer(paths); break;
                case Act.Prompt when one != null: ItemMenu.Prompt(_main, one.Path, one.IsFolder); break;
                case Act.Explore: _main.TakeFiles("explore", paths); break;
                default: return false;
            }
            return true;
        }

        /// <summary>The panel the one in use is compared with: both show a folder, and not the same one.</summary>
        (FilePanel One, FilePanel Other)? Beside => Two is { } two && two.One.Opens && two.One.Folder != null && two.Other is { Opens: true, Folder: { } } &&
            !FilePanel.Same(two.Other.Folder, two.One.Folder) ? two : ((FilePanel, FilePanel)?)null;

        ContextMenu CompareMenu()
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            m.Add(Words.Get("Compare both folders…"), Compare, tip: Words.Get("Shows all files of both side by side, also those in the folders inside."), enabled: OnDrives);
            m.Add(Words.Get("Select what differs"), PickOthers, keys: Keyed("", "Shift+F2"), tip: Words.Get("Selects in both lists what the other one does not have, or has with another size or date."));
            return menu;
        }

        bool OnDrives => Beside is { } two && !two.One.InZip && !two.Other.InZip;

        /// <summary>Two folders side by side, file by file.</summary>
        internal void Compare()
        {
            if (!OnDrives) return;
            var (one, other) = Beside.Value;
            bool first = Array.IndexOf(_shown, one) < Array.IndexOf(_shown, other);     // (the sides are those of the panels)
            string left = (first ? one : other).Folder, right = (first ? other : one).Folder;
            if (PathScope.IsUnder(left, right) || PathScope.IsUnder(right, left))
            {
                _main.Toast(Words.Get("Choose two folders that are not inside each other."));
                return;
            }
            _main.Compare(left, right);
        }

        internal void PickOthers()
        {
            if (Beside is not { } two) return;
            if (two.One.PickOthers(two.Other) + two.Other.PickOthers(two.One) == 0) _main.Toast(Words.Get("Both lists are the same."), kind: NoteKind.Done);
        }

        internal void MakeFolder()
        {
            var panel = _active;
            if ((!panel.InZip || panel.OnServer) && !panel.Finds && panel.Folder is { } folder) NewFolderDialog.Ask(_main, folder, panel.Has, panel.GoTo);
        }

        internal void MakeFile(string ending = ".txt")
        {
            if (_active is { InZip: false, Finds: false, Folder: { } folder } panel) NewFolderDialog.Ask(_main, folder, panel.Has, panel.GoTo, ending);
        }

        ContextMenu NewMenu()
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            m.Add(Words.Get("New folder") + "…", MakeFolder, "IcFolderPlus", keys: "F7");
            m.Add(Words.Get("New file") + "…", () => MakeFile(), "IcFile", enabled: !_active.InZip);
            if (_active.InZip) return menu;
            m.Line();
            AddPastes(m, _active);
            m.Line();
            foreach (var (kind, ending) in NewKinds.All()) m.Add(kind + "…", () => MakeFile(ending));
            return menu;
        }

        void Rename_Click(object sender, RoutedEventArgs e) => Do(Act.Name);
        void Delete_Click(object sender, RoutedEventArgs e) => Actions.DeleteMenu(DeleteBtn, _active.PickedCount, () => Do(Act.Recycle), () => Do(Act.Erase), () => Do(Act.ToDelete));

        // ------------------------------------------------------------------ keys

        KeyTable _keys;

        /// <summary>The keys that are for this page alone, or for something else here than elsewhere.</summary>
        internal KeyTable Keys => _keys?.Set == Settings.Current.Keys ? _keys : _keys = new KeyTable(Commands(() => this), Settings.Current.Keys);

        internal static List<Command> Commands(Func<CommanderView> page)
        {
            var all = new List<Command>();
            void Add(string name, string windows, string commander, Action<CommanderView> act, Func<CommanderView, bool> can = null, string shortly = null, bool repeats = false, Func<CommanderView, string> why = null) => all.Add(new Command
            {
                Name = name, Windows = windows, Commander = commander, Short = shortly ?? name, Repeats = repeats, Group = Words.Get("File manager"),
                Do = () => { if (page() is { } at) act(at); }, Can = () => page() is { } at && can?.Invoke(at) != false, Why = () => page() is { } at ? why?.Invoke(at) : null,
            });
            Add(Words.Get("Next panel"), "Tab", "Tab", p => p.NextPanel(1), p => p._shown.Length > 1 && p._active.ListHasKeys, repeats: true);
            Add(Words.Get("Previous panel"), "Shift+Tab", "Shift+Tab", p => p.NextPanel(-1), p => p._shown.Length > 1 && p._active.ListHasKeys, repeats: true);
            Add(Words.Get("Add panel"), "Ctrl+N", "Ctrl+N", p => p.AddPanel(p._active));
            Add(Words.Get("Close panel"), "Ctrl+Shift+W", "Ctrl+Shift+W", p => p.ClosePanel(p._active), p => p._shown.Length > 1);
            Add(Words.Get("Reopen closed tab or panel"), "Ctrl+Shift+T", "Ctrl+Shift+T", p => p.Reopen(), p => p._closed.Count > 0);
            Add(Words.Get("Copy to the other panel"), "Ctrl+Enter", "F5", p => p.Transfer(false), p => p.CopyBtn.IsEnabled, Words.Get("Copy"), why: p => p.CopyBtn.ToolTip as string);
            Add(Words.Get("Move to the other panel"), "Ctrl+Shift+Enter", "F6", p => p.Transfer(true), p => p.MoveBtn.IsEnabled, Words.Get("Move"), why: p => p.MoveBtn.ToolTip as string);
            Add(Words.Get("Preview"), "Space", "", p => p.LargeLook = !p.LargeLook, p => p.LargeLook || p._active.ListHasKeys && !TypeAhead.Going);
            Add(Words.Get("New folder"), "F7|Ctrl+Shift+N", "F7", p => p.MakeFolder(), p => p.NewFolder.IsEnabled);
            Add(Words.Get("New file"), "", "", p => p.MakeFile(), p => p.NewFolder.IsEnabled && !p._active.InZip);
            Add(Words.Get("Same folder in the other panel"), "Ctrl+Right|Ctrl+Left", "Ctrl+Right|Ctrl+Left", p => p.SameFolder(), p => p.Other != null);
            Add(Words.Get("Swap the panels"), "Ctrl+U", "Ctrl+U", p => p.Swap(), p => p.Other != null);
            Add(Words.Get("Compare both folders…"), "", "", p => p.Compare(), p => p.OnDrives);
            Add(Words.Get("Select what differs"), "", "Shift+F2", p => p.PickOthers(), p => p.Beside != null);
            Add(Words.Get("New tab"), "Ctrl+T", "Ctrl+T", p => p._active.Add(p.Folder));
            Add(Words.Get("Close tab"), "Ctrl+W", "Ctrl+W", p => p._active.Close(p._active.Current), p => p._active.Tabs.Count > 1 || p._shown.Length > 1);
            Add(Words.Get("Next tab"), "Ctrl+PgDn", "Ctrl+PgDn", p => p.NextTab(1), p => p._active.Tabs.Count > 1, repeats: true);
            Add(Words.Get("Previous tab"), "Ctrl+PgUp", "", p => p.NextTab(-1), p => p._active.Tabs.Count > 1, repeats: true);
            Add(Words.Get("Locations of the first panel"), "", "Alt+F1", p => p.Choose(0));
            Add(Words.Get("Locations of the second panel"), "", "Alt+F2", p => p.Choose(1), p => p._shown.Length > 1);
            return all;
        }

        void NextTab(int way) => _active.GoTo((_active.Current + way + _active.Tabs.Count) % _active.Tabs.Count);

        void Choose(int panel)
        {
            Use(_shown[panel]);
            _shown[panel].ChoosePlace();
        }
    }
}
