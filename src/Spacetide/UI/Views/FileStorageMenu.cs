using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using Spacetide.Core;
using Mode = Spacetide.Core.FileCompression.Mode;

namespace Spacetide.UI.Views
{
    internal static class FileStorageMenu
    {
        internal static readonly (Mode Mode, string Title, string Method, string Use)[] Choices =
        {
            (Mode.Ntfs, Words.Get("Everyday files"), "LZNT1", Words.Get("Standard NTFS compression. Stays on as you edit.")),
            (Mode.Xpress4K, Words.Get("Fast access"), "XPRESS4K", Words.Get("For frequently opened files that rarely change.")),
            (Mode.Xpress8K, Words.Get("Balanced"), "XPRESS8K", Words.Get("A balance between read speed and space saved.")),
            (Mode.Xpress16K, Words.Get("More space"), "XPRESS16K", Words.Get("Larger blocks for files you read less often.")),
            (Mode.Lzx, Words.Get("Maximum"), "LZX", Words.Get("Slower compression for files you rarely open.")),
            (Mode.Remove, Words.Get("Remove compression"), Words.Get("None"), Words.Get("Restore uncompressed storage. Requires free space."))
        };

        internal static Func<bool> ScanGuard(FileTree tree)
        {
            var source = tree.Source;
            int version = tree.Version, sourceVersion = source.Version;
            return () => source == AppState.I.Tree && source.Version == sourceVersion &&
                (tree == source || tree == ExploreScope.I.Tree) && version == tree.Version;
        }

        static bool Applies(MainWindow main, FileTree tree, IList<int> nodes) =>
            main != null && nodes.Count > 0 && !nodes.Any(n => (uint)n >= (uint)tree.Count || tree.Has(n, NodeFlags.Virtual | NodeFlags.Metadata));

        /// <summary>How Windows stores the files: compressed, or without their stretches of zeros.</summary>
        internal static void Add(ItemCollection menu, MainWindow main, FileTree tree, IList<int> nodes)
        {
            if (!Applies(main, tree, nodes)) return;
            var sameScan = ScanGuard(tree);
            bool Current()
            {
                if (sameScan() && nodes.All(tree.IsAlive)) return true;
                main.Toast(Words.Get("The scan changed. Select the items again."));
                return false;
            }
            void Review(Mode mode)
            {
                if (!Current()) return;
                if (main.IsBusy) { main.Toast(Words.Get("Wait for the current scan or file operation to finish.")); return; }
                CompressionDialog.Show(main, tree, nodes, mode);
            }
            string reason = nodes.Count == 1 ? FileCompression.Restriction(tree, nodes[0]) : null;
            MenuItem Command(string title, string icon, string tip)
            {
                var item = new MenuItem { Header = title, Icon = V.Icon(icon, 14, V.Res("Text2")),
                    ToolTip = reason != null ? CopyStatus.Reason(reason) : tip, IsEnabled = reason == null };
                ToolTipService.SetShowOnDisabled(item, true);
                return item;
            }
            var compress = Command(Words.Get("Compress"), "IcCompress", Words.Get("Review how Windows stores the selected files on disk."));
            foreach (var choice in Choices)
            {
                if (choice.Mode == Mode.Remove) compress.Items.Add(new Separator());
                var item = new MenuItem { Header = choice.Title + "…", InputGestureText = choice.Method, ToolTip = choice.Use };
                item.IsEnabled = FileCompression.Supported(choice.Mode, OsVersion.Version.Major);
                item.Click += (s, e) => Review(choice.Mode);
                compress.Items.Add(item);
            }
            compress.Items.Add(new Separator());
            var sparse = Command(Words.Get("Sparsify…"), "IcDrive", Words.Get("Gives back the space of empty stretches inside files. What is in them stays the same."));
            sparse.Click += (s, e) => Review(Mode.Sparse);
            compress.Items.Add(sparse);
            menu.Add(compress);
        }

        /// <summary>File Explorer's own menu for the same items, with what other programs put there.</summary>
        internal static void AddExplorerMenu(ContextMenu menu, MainWindow main, FileTree tree, IList<int> nodes)
        {
            if (!Applies(main, tree, nodes)) return;
            var sameScan = ScanGuard(tree);
            bool Current()
            {
                if (sameScan() && nodes.All(tree.IsAlive)) return true;
                main.Toast(Words.Get("The scan changed. Select the items again."));
                return false;
            }
            var shell = new MenuItem { Header = Words.Get("File Explorer menu…"), Icon = V.Icon("IcFolderOpen", 14, V.Res("Text2")),
                ToolTip = Words.Get("Show the commands Windows and installed apps provide for this selection.") };
            menu.Items.Add(shell);
            // The Windows menu opens where this one did: at the right-click, not where its item was clicked.
            (int X, int Y)? opened = null;
            menu.Opened += (s, e) => opened = ExplorerMenu.Where(menu);
            int parent = tree.Parent[nodes[0]];
            if (nodes.All(n => tree.Parent[n] == parent))
            {
                shell.Click += (s, e) => { if (Current()) ExplorerMenu.Show(main, nodes.Select(tree.GetPath).ToArray(), opened); };
                return;
            }
            // Shell folders can supply different verbs. Never silently use just the first file.
            shell.Header = Words.Get("File Explorer menu by folder");
            shell.Items.Add(new MenuItem { Header = Words.Get("Choose a folder"), IsEnabled = false });
            shell.SubmenuOpened += (s, e) =>
            {
                if (e.OriginalSource != shell || !Current()) return;
                shell.Items.Clear();
                foreach (var group in nodes.GroupBy(n => tree.Parent[n]))
                {
                    var paths = group.Select(tree.GetPath).ToArray();
                    string folder = FileTree.FolderOf(paths[0]);
                    var item = new MenuItem { Header = folder.Replace("_", "__"), InputGestureText = Format.Count(paths.Length) };
                    item.Click += (sender, args) => { if (Current()) ExplorerMenu.Show(main, paths, opened); };
                    shell.Items.Add(item);
                }
            };
        }
    }
}
