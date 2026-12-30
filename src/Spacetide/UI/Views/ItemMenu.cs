using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// The right-click menu of files and folders, the same and in the same order in every list and every chart: opening them, their
    /// paths, the tools they can be sent to, what a folder can be looked at for, removing them, and what Windows knows of them.
    /// </summary>
    internal static class ItemMenu
    {
        /// <summary>The words for making a folder or a drive the location.</summary>
        internal static string ShowOnly(string path) => ScanSet.IsDriveRoot(path) ? Words.Get("Show only this drive") : Words.Get("Show only this folder");

        /// <param name="own">The page's own entries, which come first; without them, the way to the item in Disk usage.</param>
        /// <param name="keys">The keys of the list the menu belongs to work: they are named.</param>
        /// <param name="map">The short menu Disk usage has: Files comes first, and what is done in a folder is in the menu there.  Its keys work in both.</param>
        /// <param name="hide">What leaves the item out of the map.</param>
        internal static ContextMenu For(MainWindow main, FileTree t, IList<int> nodes, Action<PageMenu> own = null, bool keys = true, Action<FileTree> activate = null, bool map = false, Action<PageMenu> hide = null)
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            int count = nodes.Count, node = nodes[0], files = nodes.Count(n => !t.IsDir(n));
            bool one = count == 1, dir = one && files == 0;
            string path = one ? t.GetPath(node) : null;
            bool several = one && t.IsSet && node == t.Root;   // (all the locations of a scan together)
            bool real = !several && !nodes.Any(n => t.Has(n, NodeFlags.Virtual));
            bool linux = real && (one ? Wsl.ReadOnly(path) : t.IsSet ? t.Parts.Any(Wsl.ReadOnly) && nodes.Any(n => Wsl.ReadOnly(t.GetPath(n))) : Wsl.ReadOnly(t.RootPath));
            var same = FileStorageMenu.ScanGuard(t);
            int version = t.Version;
            // on the items the menu was opened for, or on none: meanwhile the scan can have been read again
            Action Now(Action act) => () =>
            {
                // A map can show a different scan. Opening or
                // dismissing the menu must leave Explore's current location alone.
                if (activate != null && t.Version == version && t != AppState.I.Tree && nodes.All(t.IsAlive)) activate(t);
                if (same() && nodes.All(t.IsAlive)) act();
                else main.Toast(Words.Get("The scan changed. Select the items again."));
            };

            var extras = map || !real ? null : More();
            var other = extras == null ? m : new PageMenu(extras.Items);
            ItemsControl secondary = (ItemsControl)extras ?? menu;
            if (own != null) own(m);
            else if (one && !map) m.Add(Words.Get("Show in Disk usage"), Now(() => Actions.ShowInExplore(node)), "IcTreemap");
            if (map && real && (dir || nodes.All(n => t.Parent[n] == t.Parent[node]) && t.Parent[node] >= 0 && !(t.IsSet && t.Parent[node] == t.Root)))
                AddFilesPage(m, main, path ?? t.GetPath(node), dir, () => one ? null : nodes.Select(t.GetName).ToArray());
            if (dir && (real || several))
                m.Add(ShowOnly(path), Now(() => main.ShowOnlyFolder(node)), "IcFolderOpen");
            if (one && real) AddOpening(other, main, path, dir, map, primary: m);
            else if (real) m.Add(Words.Get("Open in File Explorer"), Now(() => Actions.ShowInExplorer(nodes.Select(t.GetPath).ToList())), "IcOpenExternal");
            m.Line();
            string whyKept = null;
            bool removable = real && !linux && (one ? Safety.CanDelete(t, node, path, out whyKept) : nodes.Any(n => Safety.CanDelete(t, n, out whyKept)));
            if (removable) whyKept = null;
            whyKept = linux ? Words.Get(Wsl.ReadOnlyNote) : SafetyReasons.Say(whyKept, Words.Get);
            if (real && !map)
            {
                PathCopy.AddFiles(m, main, () => nodes.Select(t.GetPath), keys);
                m.Add(Words.Get("Cut"), Now(() => Actions.Cut(main, t, nodes)), "IcCut", keys: keys ? "Ctrl+X" : null, tip: whyKept ?? Words.Get("To move to another folder with Ctrl+V, here or in File Explorer."), enabled: removable);
                if (dir && !linux && !t.Has(node, NodeFlags.Metadata)) m.Add(Words.Get("Paste"), () => _ = PasteHere.Clipboard(main, path), "IcPaste", keys: keys ? "Ctrl+V" : null, tip: Words.Get("Copied or cut files go into this folder."), enabled: FilesOut.Offered);
            }
            PathCopy.Add(secondary, main, () => several ? t.Parts : nodes.Select(t.GetPath), several ? Words.Get("Copy location paths")
                : one ? Words.Get("Copy path") : string.Format(Words.Get("Copy {0} paths"), count.ToString("N0")), shortcuts: keys && !map, canIgnore: false, formats: !map, filesCopied: real && !map);
            if (dir && real) Pins.AddTo(m, main, path, keys ? "Ctrl+D" : null);
            bool ignores = real && !nodes.Any(n => t.Has(n, NodeFlags.Metadata));
            if (map && ignores)
            {
                var hiding = new MenuItem { Header = Words.Get("Hide in Disk usage"), Icon = V.Icon("IcFilter", 14, V.Res("Text2")) };
                var inside = new PageMenu(hiding.Items);
                hide?.Invoke(inside);
                if (hiding.Items.Count > 0) menu.Items.Add(hiding);
                inside.Line();
                PathCopy.AddIgnore(hiding.Items.Count > 0 ? hiding : menu, () => nodes.Select(t.GetPath));
            }

            m.Line();
            if (real)
            {
                var tools = m.Sub(Words.Get("Tools"), "IcLogo");
                // A drive can contribute its contents to the picker. Its label has a separate command.
                bool drive = dir && ScanSet.IsDriveRoot(path);
                if (!drive && !linux) tools.Add(Words.Get("Add to Rename…"), Now(() => main.RenameFiles(t, nodes)), "IcLabel", keys: keys && !one ? "F2" : null,
                    tip: dir ? RenameView.FolderRestriction(t, node, path, RenameView.Protect().Folders) : null);
                if (dir && !linux) tools.Add(Words.Get("Add files to Rename…"), Now(() => main.RenameFolder(path, inside: true)), "IcLabel");
                tools.Add(Words.Get("Add to Copy / Move…"), Now(() => main.AddToCopy(t.Source, nodes)), "IcCopy", tip: linux ? Words.Get(Wsl.ReadOnlyNote) : null);
                tools.Add(Words.Get("Add to Delete…"), Now(() => main.ReviewDeletion(t.Source, nodes)), "IcTrash", tip: whyKept, enabled: removable);
                if (files == 0)
                {
                    tools.Add(Words.Get("Add to Duplicates…"), Now(() => { if (one) main.ShowDuplicatesFor(node); else main.TakeFiles("dupes", nodes.Select(t.GetPath).ToArray()); }), "IcFiles");
                    if (!linux) tools.Add(Words.Get("Add to Recover…"), Now(() => main.AddToRecover(nodes.Select(t.GetPath).ToArray())), "IcUndo");
                }
                else if (!linux)
                {
                    tools.Line();
                    tools.Add(one ? Words.Get("Move or sort…") : files == 1 ? Words.Get("Move or sort 1 file…") : string.Format(Words.Get("Move or sort {0} files…"), files.ToString("N0")),
                        Now(() => main.MoveFiles(t, nodes.Where(n => !t.IsDir(n)).ToList())), "IcFolderOpen");
                }
                if (!linux) FileStorageMenu.Add(tools.Items, main, t, nodes);
                if (map) AddAlike(tools);
                if (dir)
                {
                    tools.Line();
                    tools.Add(Words.Get("Largest files in this folder"), Now(() => main.ShowLargestFilesIn(node)), "IcFile");
                    tools.Add(Words.Get("Kinds of files in this folder"), Now(() => main.ShowFileTypesIn(node)), "IcShapes");
                }
            }
            if (!map) AddAlike(m);
            if (!map && ignores) PathCopy.AddIgnore(secondary, () => nodes.Select(t.GetPath));
            void AddAlike(PageMenu to)
            {
                if (!dir && one && real && Path.GetExtension(t.GetName(node)) is { Length: > 1 and < 12 } ending && ending.IndexOf(' ') < 0)
                    to.Add(string.Format(Words.Get("Show all {0} files"), ending.ToLowerInvariant().Replace("_", "__")), Now(() => main.ShowFilesEnding(t.IsAncestorOrSelf(AppState.I.ExploreRoot, node) ? AppState.I.ExploreRoot : t.Root, ending.Substring(1))), "IcFile");
            }
            m.Line();
            var apps = t == ExploreScope.I.Tree ? ExploreScope.I.Apps : AppState.I.Apps;
            var app = one && apps.AttachedTo(t) ? apps.Containing(node) : null;
            if (app != null)
                // grey, with the reason, where only the app's launcher can remove it
                m.Add(string.Format(Words.Get("Uninstall {0}…"), NameText.Shorter(app.Name, 40).Replace("_", "__")), () => Actions.Uninstall(main, app, app.Node >= 0 ? t.Alloc[app.Node] : 0), "IcApps",
                    tip: app.CanUninstall ? null : app.WhyNotUninstallIn(Words.Get), enabled: app.CanUninstall);
            if (one && real && !map && !linux)
                if (ScanSet.IsDriveRoot(path)) DriveNameDialog.AddItem(m, main, path, keys);
                else if (!t.Has(node, NodeFlags.Metadata))
                {
                    string keeps = ItemNameDialog.WhyNot(t, node, path);
                    m.Add(Words.Get("Rename") + "…", Now(() => ItemNameDialog.Ask(main, t, node)), "IcLabel", keys: keys ? "F2" : null, tip: keeps, enabled: keeps == null);
                }
            if (extras == null) Actions.AddDeleteItems(menu, count, () => Actions.Recycle(main, t, nodes), () => Actions.DeletePermanently(main, t, nodes), removable, why: whyKept);
            else Actions.AddDeleteMenu(menu, count, () => Actions.Recycle(main, t, nodes), () => Actions.DeletePermanently(main, t, nodes), removable, whyKept);
            m.Line();
            if (extras != null) menu.Items.Add(extras);
            if (one)
            {
                if (!map && !t.Has(node, NodeFlags.Virtual)) PermissionsDialog.AddItem(secondary, main, path, t, node);
                m.Add(Words.Get("Properties"), () => Actions.ShowProperties(path), "IcInfo", keys: keys ? "Alt+Enter" : null, enabled: real);
            }
            else if (!map && !linux) other.Add(Words.Get("Permission report for selected items…"), Now(() => PermissionReportDialog.Show(main, t, nodes.ToArray())), "IcShield");
            if (!map && !linux) FileStorageMenu.AddExplorerMenu(menu, main, t, nodes, secondary);
            else if (menu.Items[menu.Items.Count - 1] is Separator last) menu.Items.Remove(last);
            return menu;
        }

        /// <summary>The same Tools for items told by their paths, on the page File manager: what needs a scan takes the one on show, or has the place scanned.</summary>
        /// <param name="folders">How many of them are folders.</param>
        /// <param name="files">Those that are none.</param>
        internal static void AddTools(PageMenu m, MainWindow main, string[] paths, int folders, Func<string[]> files = null, bool keys = false)
        {
            var tools = m.Sub(Words.Get("Tools"), "IcLogo");
            bool linux = Array.Exists(paths, Wsl.ReadOnly);
            bool one = paths.Length == 1, dir = one && folders == 1, drive = dir && ScanSet.IsDriveRoot(paths[0]);
            string path = one ? paths[0] : null, kept = null;
            foreach (string item in paths)   // (of several, one that may go is enough: the page says which stay)
                if ((kept = ScanSet.IsDriveRoot(item) ? "This is a whole drive, not a folder." : one ? Safety.WhyKept(item, dir) : null) == null) break;
            kept = linux ? Words.Get(Wsl.ReadOnlyNote) : SafetyReasons.Say(kept, Words.Get);
            if (dir && !linux)
            {
                if (!drive) tools.Add(Words.Get("Add to Rename…"), () => main.RenameFolder(path), "IcLabel");
                tools.Add(Words.Get("Add files to Rename…"), () => main.RenameFolder(path, inside: true), "IcLabel");
            }
            else if (!linux) tools.Add(Words.Get("Add to Rename…"), () => main.TakeFiles("rename", paths), "IcLabel", keys: keys && !one ? "F2" : null);
            tools.Add(Words.Get("Add to Copy / Move…"), () => main.TakeFiles("copy", paths), "IcCopy", tip: linux ? Words.Get(Wsl.ReadOnlyNote) : null);
            tools.Add(Words.Get("Add to Delete…"), () => main.TakeFiles("delete", paths), "IcTrash", tip: kept, enabled: kept == null);
            if (folders == paths.Length)
            {
                tools.Add(Words.Get("Add to Duplicates…"), () => main.TakeFiles("dupes", paths), "IcFiles");
                if (!linux) tools.Add(Words.Get("Add to Recover…"), () => main.AddToRecover(paths), "IcUndo");
            }
            else if (!linux)
            {
                int count = paths.Length - folders;
                tools.Line();
                tools.Add(one ? Words.Get("Move or sort…") : count == 1 ? Words.Get("Move or sort 1 file…") : string.Format(Words.Get("Move or sort {0} files…"), count.ToString("N0")), () => main.MoveFiles(files()), "IcFolderOpen");
            }
            if (!linux) FileStorageMenu.Add(tools.Items, main, paths);
            if (one && !dir && Path.GetExtension(path) is { Length: > 1 and < 12 } ending && ending.IndexOf(' ') < 0)
                tools.Add(string.Format(Words.Get("Show all {0} files"), ending.ToLowerInvariant().Replace("_", "__")), () => main.ShowFilesEnding(FileTree.FolderOf(path), ending.Substring(1)), "IcFile");
            if (!dir) return;
            tools.Line();
            tools.Add(Words.Get("Largest files in this folder"), () => _ = main.OpenLocations("files", path), "IcFile");
            tools.Add(Words.Get("Kinds of files in this folder"), () => _ = main.OpenLocations("types", path), "IcShapes");
        }

        internal static MenuItem More() => new MenuItem { Header = Words.Get("More"), Icon = V.Icon("IcMore", 14, V.Res("Text2")) };

        /// <summary>For a row that stands for one file or folder on the disk, on a page with commands of its own: the way to it in Explore, where
        /// the scan on show has it, and the ways to open it.</summary>
        internal static void AddWays(PageMenu m, MainWindow main, string path, bool dir)
        {
            if (AppState.I.Tree?.FindByPath(path) is int node && node >= 0) m.Add(Words.Get("Show in Disk usage"), () => Actions.ShowInExplore(AppState.I.Tree?.FindByPath(path) ?? -1), "IcTreemap");
            var other = More();
            AddOpening(new PageMenu(other.Items), main, path, dir, primary: m);
            m.Items.Add(other);
        }

        /// <summary>The way to Files: a folder is opened there, a file picked in its folder.</summary>
        /// <param name="names">Several of one folder are picked there together.</param>
        static void AddFilesPage(PageMenu m, MainWindow main, string path, bool dir, Func<string[]> names = null)
        {
            string folder = dir ? path : FileTree.FolderOf(path);
            m.Add(Words.Get("Open in File manager"), () => At(main, path, folder, () => main.ShowInCommander(folder, dir ? new string[0] : names?.Invoke() ?? new[] { FileTree.NameIn(path) })), "IcColumns");
        }

        /// <summary>The ways to open one item that is on the disk, in the program for it, in File Explorer and at a prompt.</summary>
        /// <param name="map">Of the short menu, which has the way to Files already.</param>
        internal static void AddOpening(PageMenu m, MainWindow main, string path, bool dir, bool map = false, PageMenu primary = null, bool hasOpen = false)
        {
            string folder = dir ? path : FileTree.FolderOf(path);
            Action There(Action act) => () => At(main, path, folder, act);
            if (!dir)
            {
                if (!hasOpen) (primary ?? m).Add(Words.Get("Open"), () => Actions.Open(path), "IcFile");
                if (!map) m.Add(Words.Get("Open with…"), There(() => ShellOps.OpenWith(path)), "IcApps");
            }
            if (!map && main?.InUse is not CommanderView) AddFilesPage(primary ?? m, main, path, dir);
            m.Add(Words.Get("Open in File Explorer"), () => { if (dir) Actions.OpenFolder(path); else Actions.ShowInExplorer(path); }, "IcOpenExternal");
            if (map) return;
            var prompts = m.Sub(Words.Get("PowerShell here"), "IcTerminal");
            prompts.Add(Words.Get("PowerShell"), There(() => ShellOps.OpenPrompt(ShellOps.Prompt.PowerShell, folder)), "IcTerminal");
            prompts.Add(Words.Get("PowerShell as administrator"), There(() => ShellOps.OpenPrompt(ShellOps.Prompt.Administrator, folder)), "IcShield");
            // (the Command Prompt cannot stand in a folder of the network)
            prompts.Add(Words.Get("Command Prompt"), There(() => ShellOps.OpenPrompt(ShellOps.Prompt.Command, folder)), "IcTerminal", enabled: !folder.StartsWith(@"\\", StringComparison.Ordinal));
            if (File.Exists(ShellOps.Terminal)) prompts.Add(Words.Get("Windows Terminal"), There(() => ShellOps.OpenPrompt(ShellOps.Prompt.Terminal, folder)), "IcTerminal");
        }

        static async void At(MainWindow main, string path, string folder, Action act)
        {
            try
            {
                // (a drive that sleeps, or a share that is off, takes its time to answer: the window does not wait for it)
                if (!await Task.Run(() => ShellOps.There(path) || Directory.Exists(folder))) throw new DirectoryNotFoundException();
                act();
            }
            catch (Exception ex) { main.Toast(string.Format(Words.Get("Could not open {0}"), path) + (ex is DirectoryNotFoundException ? "" : ": " + ex.GetBaseException().Message), kind: NoteKind.Problem); }
        }

        internal static void Prompt(MainWindow main, string path, bool dir)
        {
            string folder = dir ? path : FileTree.FolderOf(path);
            At(main, path, folder, () => ShellOps.OpenPrompt(ShellOps.Prompt.PowerShell, folder));
        }

        // Above this many, the menu keeps to what needs no place in the scan: to look each up would hold it back.
        const int MostLookedUp = 10000;

        /// <summary>The menu of rows in a page's own list, told by their paths: taking them off the list, then the menu every file and folder
        /// has, or what of it can be done without a scan that holds them all.</summary>
        /// <param name="here">The commands that bring items to this page: they are on its list already.</param>
        internal static ContextMenu ForListed(MainWindow main, Func<IEnumerable<string>> paths, int count, bool folder, Action takeOff, out bool scanned, params string[] here)
        {
            var tree = AppState.I.Tree;
            var nodes = tree == null || count > MostLookedUp ? null : paths().Select(tree.FindByPath).ToList();
            scanned = nodes != null && !nodes.Contains(-1);
            var menu = scanned ? For(main, tree, nodes) : ByPath(main, paths, count == 1 ? paths().First() : null, folder);
            foreach (var item in All(menu))
            {
                if (item.InputGestureText is "Del" or "Shift+Del" or "Ctrl+X" or "Ctrl+V" or "F2") item.InputGestureText = null;   // (here Del takes rows off the list, and Ctrl+V adds to it)
                if (!here.Contains(item.Header as string)) continue;
                item.IsEnabled = false;
                item.InputGestureText = Words.Get("Already in list");
            }
            menu.Items.Insert(0, ToolList.RemoveItem(takeOff));
            menu.Items.Insert(1, new Separator());
            return menu;
        }

        /// <summary>Every entry of a menu, with those of its submenus.</summary>
        internal static IEnumerable<MenuItem> All(ItemsControl menu) =>
            menu.Items.OfType<MenuItem>().SelectMany(item => All(item).Prepend(item));

        static ContextMenu ByPath(MainWindow main, Func<IEnumerable<string>> paths, string path, bool folder)
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            if (path != null)
            {
                AddOpening(items, main, path, folder);
                items.Line();
            }
            PathCopy.AddFiles(items, main, paths, keys: true);
            PathCopy.Add(menu, main, paths, path != null ? null : Words.Get("Copy paths"));
            if (path == null) return menu;
            if (folder) Pins.AddTo(items, main, path);
            items.Line();
            items.Add(Words.Get("Properties"), () => Actions.ShowProperties(path), "IcInfo");
            return menu;
        }

        /// <summary>What a key does with the rows picked; the first ones have a key every list of files answers by itself.</summary>
        internal enum Act { None, Name, Copy, CopyPath, Cut, Paste, Properties, Pin, Recycle, Erase, ToCopy, ToMove, ToDelete, ToRename, Explorer, Prompt, Explore }

        /// <summary>What is picked in a list of files, for the keys that are not the list's own.</summary>
        internal static readonly DependencyProperty PickedProperty = DependencyProperty.RegisterAttached("Picked", typeof(Func<(FileTree Tree, IList<int> Nodes)>), typeof(ItemMenu));
        /// <summary>For a chart: the one item the keyboard is on there.</summary>
        internal static void SetPicked(UIElement chart, Func<(FileTree Tree, int Node)> item) => chart.SetValue(PickedProperty, new Func<(FileTree, IList<int>)>(() =>
            item() is { Node: >= 0, Tree: { } tree } picked && tree.Source == AppState.I.Tree ? (tree, new[] { picked.Node }) : default));
        internal static Func<(FileTree Tree, IList<int> Nodes)> GetPicked(DependencyObject list) => (Func<(FileTree Tree, IList<int> Nodes)>)list.GetValue(PickedProperty);

        internal static Act ActOf(KeyEventArgs e) => Keyboard.Modifiers switch
        {
            ModifierKeys.None when e.Key == Key.F2 => Act.Name,
            ModifierKeys.Alt when e.Key == Key.System && e.SystemKey == Key.Enter => Act.Properties,
            ModifierKeys.Control => e.Key switch { Key.C => Act.Copy, Key.X => Act.Cut, Key.V => Act.Paste, Key.D => Act.Pin, _ => Act.None },
            ModifierKeys.Control | ModifierKeys.Shift when e.Key == Key.C => Act.CopyPath,
            _ => Act.None
        };

        /// <summary>One of the keys <see cref="OnKey"/> answers, before the rows picked are gathered for it.</summary>
        internal static bool IsKey(KeyEventArgs e) => ActOf(e) != Act.None;

        /// <summary>The keys the menu names for the items picked.  (Removing them has its own with the list.)</summary>
        internal static bool OnKey(KeyEventArgs e, MainWindow main, FileTree t, IList<int> nodes) =>
            IsKey(e) && Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase && Do(ActOf(e), main, t, nodes) && (e.Handled = true);

        /// <summary>False where it is nothing for these items.</summary>
        internal static bool Do(Act act, MainWindow main, FileTree t, IList<int> nodes)
        {
            if (t == null || nodes.Count == 0 || nodes.Any(n => n < 0 || t.IsSet && n == t.Root || t.Has(n, NodeFlags.Virtual))) return false;
            string path = nodes.Count == 1 ? t.GetPath(nodes[0]) : null;
            bool dir = path != null && t.IsDir(nodes[0]);
            switch (act)
            {
                case Act.Name when path != null && ScanSet.IsDriveRoot(path):
                    DriveNameDialog.Ask(main, path);
                    break;
                case Act.Name when path != null && !t.Has(nodes[0], NodeFlags.Metadata):
                    ItemNameDialog.Ask(main, t, nodes[0]);
                    break;
                case Act.Name or Act.ToRename:
                    main.RenameFiles(t, nodes);
                    break;
                case Act.CopyPath:
                    Actions.CopyPath(PathCopy.Format(nodes.Select(t.GetPath), PathCopy.Form.Quoted), main);
                    break;
                case Act.Copy:
                    Actions.CopyFiles(nodes.Select(t.GetPath), main);
                    break;
                case Act.Cut:
                    Actions.Cut(main, t, nodes);
                    break;
                case Act.Paste when dir:
                    _ = PasteHere.Clipboard(main, path);
                    break;
                case Act.Properties when path != null:
                    Actions.ShowProperties(path);
                    break;
                case Act.Pin when dir:
                    Pins.Toggle(main, path);
                    break;
                case Act.Recycle:
                    Actions.Recycle(main, t, nodes);
                    break;
                case Act.Erase:
                    Actions.DeletePermanently(main, t, nodes);
                    break;
                case Act.ToCopy or Act.ToMove:
                    main.AddToCopy(t.Source, nodes, move: act == Act.ToMove);
                    break;
                case Act.ToDelete:
                    main.ReviewDeletion(t.Source, nodes);
                    break;
                case Act.Explorer when dir:
                    Actions.OpenFolder(path);
                    break;
                case Act.Explorer:
                    Actions.ShowInExplorer(nodes.Select(t.GetPath).ToList());
                    break;
                case Act.Prompt when path != null:
                    Prompt(main, path, dir);
                    break;
                case Act.Explore when path != null:
                    Actions.ShowInExplore(nodes[0]);
                    break;
                default: return false;
            }
            return true;
        }
    }
}
