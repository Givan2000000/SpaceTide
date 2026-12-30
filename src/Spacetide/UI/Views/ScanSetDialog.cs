using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Rename;

namespace Spacetide.UI.Views
{
    enum LocationUse { Scan, Compare, Browse, Filter, Drives, Add, Recover, Organize, FindFiles, Delete, Copy, Ignore, Folder, Group }

    /// <summary>
    /// The window that opens a scan, sets the scope of a tool (<see cref="Places"/>) or adds items to a work list
    /// (<see cref="FindFilesDialog"/>). The caller owns the selection. Closing the window discards all drafts.
    /// </summary>
    sealed class ScanSetDialog
    {
        static readonly HashSet<Window> Opening = new HashSet<Window>();

        readonly Window _w;
        readonly List<VolumeInfo> _drives;
        readonly Places _places;
        readonly string _list;   // the page the picked items are added to
        readonly FrameworkElement _shell;   // the card with its shadow behind it
        /// <summary>The card (also what the screenshot mode draws).</summary>
        public readonly Border Card;

        /// <summary>The picker of Add in Rename, Delete and Copy / Move. After <see cref="Show"/>, its Result holds what was chosen.</summary>
        internal FindFilesDialog Search { get; }

        /// <summary>Asks; returns what to scan (a set, or one folder), or null when cancelled.</summary>
        /// <param name="open">What is open now. It is marked, not ticked: only what the person chooses is scanned.</param>
        public static async Task<string> AskAsync(Window owner, string initial = null, LocationUse use = LocationUse.Scan, Func<string, bool> canOpen = null, string open = null) =>
            (await ShowAsync(owner, initial, use, canOpen, open))?._places.Result;

        /// <summary>Browse for one folder. Open immediately while the drive list is read in the background.</summary>
        internal static string PickFolder(Window owner, string title, string initial)
        {
            string path = Controls.PickFrame.PathsIn(initial?.Trim() ?? "") is { Length: 1 } paths ? paths[0] : null;
            var dialog = new ScanSetDialog(owner, path, new List<VolumeInfo>(), LocationUse.Folder,
                watch: new DriveWatch(), folderTitle: title);
            dialog.Show();
            return dialog._places.Result;
        }

        internal static async Task<(string Target, List<VolumeInfo> Drives)> AskRecoveryAsync(Window owner, string initial)
        {
            var dialog = await ShowAsync(owner, initial, LocationUse.Recover, null);
            return (dialog?._places.Result, dialog?._drives);
        }

        static async Task<ScanSetDialog> ShowAsync(Window owner, string initial, LocationUse use, Func<string, bool> canOpen, string open = null)
        {
            owner ??= Application.Current.MainWindow;
            if (!owner.IsVisible || !Opening.Add(owner)) return null;
            var main = owner as MainWindow;
            var page = main?.ViewHost.Content;
            try
            {
                // Give fast drives a chance to populate the first layout. A slow device must not
                // hold up the folder field, Browse or the close button.
                var watch = new DriveWatch();
                if (!watch.Began.IsCompleted) await Task.WhenAny(watch.Began, Task.Delay(50));
                if (!owner.IsVisible || main?.ViewHost.Content != page)
                {
                    watch.Close();
                    return null;
                }
                var dialog = new ScanSetDialog(owner, initial, new List<VolumeInfo>(), use, canOpen, watch: watch, open: open);
                dialog.Show();
                return dialog;
            }
            finally { Opening.Remove(owner); }
        }

        /// <param name="source">The locations to choose from; null: This PC.</param>
        /// <param name="copying">Items to copy or move: a folder is one item with everything in it, as for
        /// <paramref name="deleting"/>, and what a deletion would refuse can be picked too.</param>
        /// <param name="names">The Rename page's list, instead of the paths in <paramref name="listed"/>.</param>
        internal static ScanSetDialog AddItems(Window owner, string source, IEnumerable<string> listed, bool deleting, bool includeSubfolders = false,
            bool copying = false, RenameList names = null, bool ignoring = false, bool moving = false)
        {
            return new ScanSetDialog(owner, null, new List<VolumeInfo>(), ignoring ? LocationUse.Ignore : copying ? LocationUse.Copy : deleting ? LocationUse.Delete : LocationUse.Add,
                initialFolder: source, moving: moving, includeSubfolders: includeSubfolders, listed: names != null ? ListedPaths.Of(names) : ListedPaths.Of(listed));
        }

        /// <summary>Asked when folders are dropped or pasted on the Rename page: what to add from each of them.
        /// The same items to add as in the picker, without the list to find in.</summary>
        internal static ScanSetDialog AddDropped(Window owner, IList<(string Path, bool Folder)> dropped, RenameList names,
            FolderUse rule) =>
            new ScanSetDialog(owner, null, new List<VolumeInfo>(), LocationUse.Add, listed: ListedPaths.Of(names), dropped: dropped, dropRule: rule);

        internal bool Show() => Dialogs.ShowModal(_w, Leave) == true;

#if TESTS   // the developer copy only: tests and screenshots use it
        internal static string Ask(Window owner, string initial, LocationUse use, List<VolumeInfo> drives,
            Func<string, bool> canOpen = null, Task<List<VolumeInfo>> read = null)
        {
            var dialog = new ScanSetDialog(owner, initial, new List<VolumeInfo>(), use, canOpen, watch: new DriveWatch(read ?? Task.FromResult(drives)));
            dialog.Show();
            return dialog._places?.Result;
        }

        /// <summary>Screenshots: the card as it would open, without a window.</summary>
        internal static FrameworkElement ForRender(string initial, List<VolumeInfo> drives, LocationUse use = LocationUse.Scan, string state = null)
        {
            // ("waiting": the drives never answer)
            var never = state == "waiting" ? new TaskCompletionSource<List<VolumeInfo>>().Task : null;
            var d = new ScanSetDialog(null, initial, new List<VolumeInfo>(), use, watch: new DriveWatch(never ?? Task.FromResult(drives)), initialFolder: use is LocationUse.Add or LocationUse.Delete or LocationUse.Copy ? initial : null);
            d._w.Content = null;   // the card goes on the page instead of in its own window
            d._shell.LayoutTransform = Transform.Identity; // the page already applies the UI scale
            if (state != null && never == null) d._shell.Loaded += async (s, e) =>
            {
                if (d._places != null) await d._places.ForRender(state);
                else await d.Search.ForRender(state);
                if (state == "leave") d.Leave();
            };
            return d._shell;
        }
#endif

        ScanSetDialog(Window owner, string initial, List<VolumeInfo> drives, LocationUse use = LocationUse.Scan, Func<string, bool> canOpen = null,
            string initialFolder = null, bool includeSubfolders = false, DriveWatch watch = null, ListedPaths listed = null,
            IList<(string Path, bool Folder)> dropped = null, FolderUse dropRule = FolderUse.Self, string open = null, string folderTitle = null, bool moving = false)
        {
            _drives = drives;
            _list = Words.Get(use == LocationUse.Delete ? "Delete" : use == LocationUse.Copy ? "Copy / Move" : use == LocationUse.Ignore ? "Ignore list" : "Rename");
            owner = owner ?? Application.Current?.MainWindow;
            var (title, help) = use switch
            {
                LocationUse.Folder => (folderTitle ?? Words.Get("Choose where the items go"), "Choose a folder or enter its full path, such as E:\\Backup."),
                LocationUse.Scan => ("Choose what to scan", "Choose the drives and folders to include in one scan."),
                LocationUse.Compare => ("Choose locations for Duplicates", "Compare files across the selected drives and folders. Overlapping folders count once."),
                LocationUse.Browse => ("Choose locations", "Open existing results or scan a new location for this view."),
                LocationUse.Drives => ("Show drives", "Choose a drive letter to see the drive it is on."),
                LocationUse.Filter => ("Choose locations", "Show items from the selected drives and folders."),
                LocationUse.FindFiles => ("Choose locations", "Select the drives or folders to choose from."),
                LocationUse.Organize => ("Choose source locations", "Choose the folders or drives whose files you want to move or sort."),
                LocationUse.Recover => ("Choose locations for Recover", "Choose local folders to find what was deleted from them, or a whole drive to search its free space too."),
                LocationUse.Delete => ("Add items to Delete", null),
                LocationUse.Copy => ("Add items to Copy / Move", null),
                LocationUse.Ignore => ("Add to ignore list", null),
                _ => ("Add items to Rename", null),
            };
            string caption = use == LocationUse.Folder ? title : Words.Get(title);
            _w = Dialogs.NewWindow(owner, caption);
            FrameworkElement body = help == null
                ? Search = new FindFilesDialog(_w, initialFolder, listed ?? ListedPaths.None, _list, use == LocationUse.Add, includeSubfolders, dropped, dropRule, use is LocationUse.Copy or LocationUse.Ignore, use == LocationUse.Ignore, moving)
                : _places = new Places(_w, use, initial, drives, canOpen, watch, open);
            FrameworkElement said = null;
            if (help != null)
            {
                said = V.Text(Words.Get(help), null, brush: V.Res("Text2"));
                said.ToolTip = Words.Get(help);
            }
            var header = Dialogs.Header(_w.Title, Leave, beside: said ?? Search.Beside);
            header.Margin = new Thickness(21, 12, 16, 8);   // (its cross stands under the window's own; all else begins where the lists do)
            DockPanel.SetDock(header, Dock.Top);
            var panel = new DockPanel { Children = { header, body } };
            Card = Dialogs.Card(_w, panel, panes: true);
            var room = Dialogs.Room(use == LocationUse.Folder ? owner as MainWindow ?? owner?.Owner as MainWindow : owner, padded: false);
            // Drives alone, or a question about what was dropped, need only the room of what they hold.
            bool small = use == LocationUse.Drives || dropped != null;
            panel.Width = Math.Min(small ? 600 : 1200, room.Width);
            if (small) panel.MaxHeight = room.Height;
            else panel.Height = Math.Min(660, room.Height);
            _shell = (FrameworkElement)_w.Content;
            _w.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == Card) Dialogs.MoveCard(_w, e); };
            _w.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;   // (the cross in the title answers to Esc too, and would ask a second time)
                Leave();
            };
        }

        /// <summary>Closed by the x, Esc or a click beside the card: what was picked and not added is not lost without a word.</summary>
        void Leave()
        {
            int unsaved = Search?.Unsaved ?? 0;
            if (unsaved > 0)
            {
                bool one = unsaved == 1;
                string count = unsaved.ToString("N0");
                if (Dialogs.Choose(_w, one ? Words.Get("Leave without adding 1 item?") : string.Format(Words.Get("Leave without adding {0} items?"), count),
                    one ? string.Format(Words.Get("The item you picked will not be added. Your {0} list is not changed."), _list)
                        : string.Format(Words.Get("The {0} items you picked will not be added. Your {1} list is not changed."), count, _list),
                    new[] { Words.Get("Leave"), Words.Get("Keep choosing") }, primaryIndex: 1) != 0) return;
            }
            _w.Close();
        }
    }
}
