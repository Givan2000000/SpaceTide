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

        /// <param name="own">The page's own entries, which come first; without them, the way to the item in Explore.</param>
        /// <param name="keys">The keys of the list the menu belongs to work: they are named.</param>
        internal static ContextMenu For(MainWindow main, FileTree t, IList<int> nodes, Action<PageMenu> own = null, bool keys = true, Action<FileTree> activate = null)
        {
            var menu = new ContextMenu();
            var m = new PageMenu(menu.Items);
            int count = nodes.Count, node = nodes[0], files = nodes.Count(n => !t.IsDir(n));
            bool one = count == 1, dir = one && files == 0;
            string path = one ? t.GetPath(node) : null;
            bool several = one && t.IsSet && node == t.Root;   // (all the locations of a scan together)
            bool real = !several && !nodes.Any(n => t.Has(n, NodeFlags.Virtual));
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

            if (own != null) own(m);
            else if (one) m.Add(Words.Get("Show in Explore"), Now(() => Actions.ShowInExplore(node)), "IcTreemap");
            if (dir && (real || several))
                m.Add(ShowOnly(path), Now(() => main.ShowOnlyFolder(node)), "IcFolderOpen");
            if (one && real) AddOpening(m, main, path, dir);
            else if (real) m.Add(Words.Get("Open in File Explorer"), Now(() => Actions.ShowInExplorer(nodes.Select(t.GetPath).ToList())), "IcOpenExternal");
            m.Line();
            string whyKept = null;
            bool removable = real && (!one || Safety.CanDelete(t, node, path, out whyKept));
            whyKept = SafetyReasons.Say(whyKept, Words.Get);
            if (real)
            {
                PathCopy.AddFiles(m, main, () => nodes.Select(t.GetPath), keys);
                m.Add(Words.Get("Cut"), Now(() => Actions.Cut(main, t, nodes)), null, keys: keys ? "Ctrl+X" : null, tip: whyKept ?? Words.Get("To move to another folder with Ctrl+V, here or in File Explorer."), enabled: removable);
                if (dir && !t.Has(node, NodeFlags.Metadata)) m.Add(Words.Get("Paste"), () => _ = PasteHere.Clipboard(main, path), null, keys: keys ? "Ctrl+V" : null, tip: Words.Get("Copied or cut files go into this folder."), enabled: FilesOut.Offered);
            }
            PathCopy.Add(menu, main, () => several ? t.Parts : nodes.Select(t.GetPath), several ? Words.Get("Copy location paths")
                : one ? Words.Get("Copy path") : string.Format(Words.Get("Copy {0} paths"), count.ToString("N0")), shortcuts: keys, canIgnore: false);
            if (dir && real) Pins.AddTo(m, main, path, keys ? "Ctrl+D" : null);

            m.Line();
            if (real)
            {
                var tools = m.Sub(Words.Get("Tools"), "IcLogo");
                // A drive can contribute its contents to the picker. Its label has a separate command.
                bool drive = dir && ScanSet.IsDriveRoot(path);
                tools.Add(drive ? Words.Get("Add files to Rename…") : Words.Get("Add to Rename…"), Now(() => main.RenameFiles(t, nodes)), "IcLabel", keys: keys && !one ? "F2" : null,
                    tip: dir && !drive ? RenameView.FolderRestriction(t, node, path, RenameView.Protect().Folders) : null);
                tools.Add(Words.Get("Add to Copy / Move…"), Now(() => main.AddToCopy(t.Source, nodes)), "IcCopy");
                tools.Add(Words.Get("Add to Delete…"), Now(() => main.ReviewDeletion(t.Source, nodes)), "IcTrash", tip: whyKept, enabled: removable);
                if (dir)
                {
                    tools.Add(Words.Get("Add to Duplicates…"), Now(() => main.ShowDuplicatesFor(node)), "IcFiles");
                    tools.Add(Words.Get("Add to Recover…"), Now(() => main.AddToRecover(path)), "IcUndo");
                }
                else if (files > 0)
                {
                    tools.Line();
                    tools.Add(one ? Words.Get("Move or sort…") : files == 1 ? Words.Get("Move or sort 1 file…") : string.Format(Words.Get("Move or sort {0} files…"), files.ToString("N0")),
                        Now(() => main.MoveFiles(t, nodes.Where(n => !t.IsDir(n)).ToList())), "IcFolderOpen");
                }
                FileStorageMenu.Add(tools.Items, main, t, nodes);
                if (dir)
                {
                    tools.Line();
                    tools.Add(Words.Get("Largest files in this folder"), Now(() => main.ShowLargestFilesIn(node)), "IcFile");
                    tools.Add(Words.Get("Kinds of files in this folder"), Now(() => main.ShowFileTypesIn(node)), "IcShapes");
                }
            }
            if (!dir && one && real && Path.GetExtension(t.GetName(node)) is { Length: > 1 and < 12 } ending && ending.IndexOf(' ') < 0)
                m.Add(string.Format(Words.Get("Show all {0} files"), ending.ToLowerInvariant().Replace("_", "__")), Now(() => main.ShowFilesEnding(t.IsAncestorOrSelf(AppState.I.ExploreRoot, node) ? AppState.I.ExploreRoot : t.Root, ending.Substring(1))), "IcFile");
            if (real && !nodes.Any(n => t.Has(n, NodeFlags.Metadata))) PathCopy.AddIgnore(menu, () => nodes.Select(t.GetPath));
            m.Line();
            var apps = t == ExploreScope.I.Tree ? ExploreScope.I.Apps : AppState.I.Apps;
            var app = one && apps.AttachedTo(t) ? apps.Containing(node) : null;
            if (app != null)
                // grey, with the reason, where only the app's launcher can remove it
                m.Add(string.Format(Words.Get("Uninstall {0}…"), NameText.Shorter(app.Name, 40).Replace("_", "__")), () => Actions.Uninstall(main, app, app.Node >= 0 ? t.Alloc[app.Node] : 0), "IcApps",
                    tip: app.CanUninstall ? null : app.WhyNotUninstallIn(Words.Get), enabled: app.CanUninstall);
            if (one && real)
                if (ScanSet.IsDriveRoot(path)) DriveNameDialog.AddItem(m, main, path, keys);
                else if (!t.Has(node, NodeFlags.Metadata))
                {
                    string keeps = ItemNameDialog.WhyNot(t, node, path);
                    m.Add(Words.Get("Rename") + "…", Now(() => ItemNameDialog.Ask(main, t, node)), "IcLabel", keys: keys ? "F2" : null, tip: keeps, enabled: keeps == null);
                }
            Actions.AddDeleteItems(menu, count, () => Actions.Recycle(main, t, nodes), () => Actions.DeletePermanently(main, t, nodes), removable, why: whyKept);
            m.Line();
            if (one)
            {
                PermissionsDialog.AddItem(menu, main, t, node, path);
                m.Add(Words.Get("Properties"), () => Actions.ShowProperties(path), "IcInfo", keys: keys ? "Alt+Enter" : null, enabled: real);
            }
            else m.Add(Words.Get("Permission report for selected items…"), Now(() => PermissionReportDialog.Show(main, t, nodes.ToArray())), "IcShield");
            FileStorageMenu.AddExplorerMenu(menu, main, t, nodes);
            return menu;
        }

        /// <summary>For a row that stands for one file or folder on the disk, on a page with commands of its own: the way to it in Explore, where
        /// the scan on show has it, and the ways to open it.</summary>
        internal static void AddWays(PageMenu m, MainWindow main, string path, bool dir)
        {
            if (AppState.I.Tree?.FindByPath(path) is int node && node >= 0) m.Add(Words.Get("Show in Explore"), () => Actions.ShowInExplore(AppState.I.Tree?.FindByPath(path) ?? -1), "IcTreemap");
            AddOpening(m, main, path, dir);
        }

        /// <summary>The ways to open one item that is on the disk, in the program for it, in File Explorer and at a prompt.</summary>
        internal static void AddOpening(PageMenu m, MainWindow main, string path, bool dir)
        {
            string folder = dir ? path : FileTree.FolderOf(path);
            Action There(Action act) => () => At(main, path, folder, act);
            if (!dir)
            {
                m.Add(Words.Get("Open"), () => Actions.Open(path), "IcFile");
                m.Add(Words.Get("Open with…"), There(() => ShellOps.OpenWith(path)));
            }
            m.Add(Words.Get("Open in File Explorer"), () => { if (dir) Actions.OpenFolder(path); else Actions.ShowInExplorer(path); }, "IcOpenExternal");
            var prompts = m.Sub(Words.Get("PowerShell here"), "IcTerminal");
            prompts.Add(Words.Get("PowerShell"), There(() => ShellOps.OpenPrompt(ShellOps.Prompt.PowerShell, folder)));
            prompts.Add(Words.Get("PowerShell as administrator"), There(() => ShellOps.OpenPrompt(ShellOps.Prompt.Administrator, folder)));
            // (the Command Prompt cannot stand in a folder of the network)
            prompts.Add(Words.Get("Command Prompt"), There(() => ShellOps.OpenPrompt(ShellOps.Prompt.Command, folder)), enabled: !folder.StartsWith(@"\\", StringComparison.Ordinal));
            if (File.Exists(ShellOps.Terminal)) prompts.Add(Words.Get("Windows Terminal"), There(() => ShellOps.OpenPrompt(ShellOps.Prompt.Terminal, folder)));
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

        static Act ActOf(KeyEventArgs e) => Keyboard.Modifiers switch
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
