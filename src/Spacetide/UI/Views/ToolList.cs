#if !NATIVE_PASTE
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Spacetide.UI.Controls;
#endif

namespace Spacetide.UI.Views
{
    /// <summary>
    /// What the pages that do something with a list of picked files and folders (Rename, Copy / Move, Delete) say and
    /// do alike, kept in one place so that they stay alike: what a batch is called, and how rows leave the list -
    /// "Remove from list" on a right-click, and Del.  Neither changes anything on the disk.  The list itself that
    /// Copy / Move and Delete show is <see cref="Controls.QueueList"/>; the buttons and the hint they share with
    /// Rename are the styles AddItems, ClearList, ListedNames and DropHint.
    /// </summary>
    static class ToolList
    {
#if !NATIVE_PASTE
        /// <summary>The strip once a run is over: the drive it changed and the room on it now, and that it can be undone, or what is to be said instead.</summary>
        internal static void ShowAfter(ChosenCard card, Core.VolumeInfo drive, bool undo, string otherwise = null)
        {
            string later = undo ? Words.Get("Undo here, or later in the action log") : otherwise;
            card.Visibility = drive == null && later == null ? Visibility.Collapsed : Visibility.Visible;
            if (drive == null) card.Show(ItemSymbol.Sign("IcCheck", "Success"), later, null);
            else card.Show(ItemSymbol.ForPath(drive.Root, folder: true), drive.DisplayNameIn(Words.Get), later, new Fact(Core.Format.Bytes(drive.FreeBytes), Words.Get("Free now")),
                ChosenCard.Used(drive.UsedBytes, drive.TotalBytes));
        }

        /// <summary>The second click of a double click on the button that starts does not press what took its place, where the work was done at once.</summary>
        internal static void NoSecondClick(UIElement strip) => strip.PreviewMouseLeftButtonDown += (s, e) => e.Handled = e.ClickCount > 1;

#endif
#if !NATIVE_PASTE
        /// <summary>Said by the empty list: other pages fill themselves from the scan, these do not.</summary>
        internal static string FilledByHand => Words.Get("Only what you add is listed here. A scan does not fill this list.");
        /// <summary>What Clear list says, with an Undo.</summary>
        internal static string Cleared => Words.Get("List cleared. No files were deleted.");
        /// <summary>What a second look at a list found missing.</summary>
        internal static string Gone(int count) => count == 1 ? Words.Get("1 no longer there") : string.Format(Words.Get("{0} no longer there"), count.ToString("N0"));
        /// <summary>Why Refresh has nothing to do on a page with an empty list.</summary>
        internal static string NothingToCheck => Words.Get("Nothing in the list yet") + ". " + Words.Get("Add files or folders first.");

        /// <summary>The button that pauses says what it does now; that the work goes on needs no explaining.</summary>
        internal static void ShowPause(System.Windows.Controls.Button button, bool paused)
        {
            button.Content = Words.Get(paused ? "Resume" : "Pause");
            button.ToolTip = paused ? null : Words.Get("Hold the work where it is. It goes on when you resume it.");
        }
#endif
        /// <summary>"1 file", "3 folders", "5 items": what the action button and the questions call a batch.</summary>
        public static string Items(long count, long folders) => folders == 0 ? Count(count, "file", "files") :
            folders == count ? Count(count, "folder", "folders") : Count(count, "item", "items");

        public static string Count(long count, string one, string many) => $"{count:N0} {Words.Get(count == 1 ? one : many)}";

        /// <summary>A sentence about so many: <paramref name="one"/> for one, else <paramref name="many"/> with the number as {0}; <paramref name="more"/> is {1} in both.</summary>
        public static string Say(long count, string one, string many, string more = null) => string.Format(Words.Get(count == 1 ? one : many), count.ToString("N0"), more);

#if !NATIVE_PASTE
        /// <summary>What a scan has read: "1,204 files in 31 folders, 3.2 GB on disk".</summary>
        public static string Read(long files, long folders, long bytes, Func<long, string> number) => files == 1 || folders == 1
            ? Count(files, "file", "files") + ", " + Count(folders, "folder", "folders") + ", " + Core.Format.Bytes(bytes)
            : string.Format(Words.Get("{0} files in {1} folders, {2} on disk"), number(files), number(folders), Core.Format.Bytes(bytes));
#endif
        /// <summary>What a folder in the list holds: "12 files, 3 subfolders".</summary>
        public static string Contents(long files, long folders) => Count(files, "file", "files") + ", " + Count(folders, "subfolder", "subfolders");

        /// <summary>What a paste holds, as File Explorer said it (<see cref="Core.PickedKinds"/>): "5 files and 2 folders",
        /// "7 files", "2 folders", or "7 items" while it is not known which are folders (<paramref name="folders"/> -1).
        /// The paste's question, its window and its row in the list of transfers say it alike.</summary>
        public static string Picked(long count, long folders) => folders < 0 || folders > count ? Count(count, "item", "items") :
            folders == 0 || folders == count ? Items(count, folders) :
            string.Format(Words.Get("{0} and {1}"), Count(count - folders, "file", "files"), Count(folders, "folder", "folders"));

        /// <summary>Where picked items come from: the folder they are all in, or "Several folders". Compares each path's
        /// folder with the first one's in place, without a string per item, and stops at the first that differs.</summary>
        public static string From(string[] paths)
        {
            if (paths == null || paths.Length == 0) return "";
            int length = Parent(paths[0]);
            for (int i = 1; i < paths.Length; i++)
                if (Parent(paths[i]) != length || string.Compare(paths[i], 0, paths[0], 0, length, System.StringComparison.OrdinalIgnoreCase) != 0)
                    return Words.Get("Several folders");
            return length == 0 ? paths[0] : paths[0].Substring(0, length);
        }

        // How much of a path is its folder: "D:\Photos" of "D:\Photos\a.jpg" (and of "D:\Photos\Album\"), "D:\" of "D:\a.jpg".
        static int Parent(string path)
        {
            int end = path.Length;
            while (end > 3 && path[end - 1] == '\\') end--;
            int slash = path.LastIndexOf('\\', end - 1);
            if (slash < 0) return 0;
            return slash == 2 && path[1] == ':' ? 3 : slash;
        }

#if !NATIVE_PASTE
        /// <summary>Whether a path is inside one of the folders.</summary>
        internal static bool Inside(string path, HashSet<string> folders)
        {
            for (int i = path.LastIndexOf('\\'); i > 2 && folders.Count > 0; i = path.LastIndexOf('\\', i - 1))
                if (folders.Contains(path.Substring(0, i))) return true;
            return false;
        }

        /// <summary>Items without those inside a folder among them, which goes with everything in it.</summary>
        internal static T[] WithoutCovered<T>(T[] items, StringComparer paths) where T : Core.IPickedItem
        {
            var folders = Folders(items, paths);
            return folders.Count == 0 ? items : Array.FindAll(items, item => !Inside(item.Path, folders));
        }

        internal static HashSet<string> Folders<T>(IEnumerable<T> items, StringComparer paths) where T : Core.IPickedItem =>
            new HashSet<string>(items.Where(item => item.IsFolder).Select(item => item.Path), paths);

        /// <summary>Takes what a run dealt with off its list, and returns it: undone, the run gives the list back too.</summary>
        internal static T[] TakeOff<T>(Dictionary<string, T> list, IEnumerable<T> items) where T : Core.IListedItem
        {
            var taken = items.ToArray();
            if (taken.Length == list.Count) list.Clear();
            else foreach (var item in taken) list.Remove(item.Path);
            return taken;
        }

        /// <summary>Only list what Undo actually restored. A different file may now occupy a skipped name.
        /// A folder can be listed as a unit even when its files moved one by one.</summary>
        internal static async System.Threading.Tasks.Task ListAgain<T>(Dictionary<string, T> list, T[] taken,
            IEnumerable<string> restored, QueueList picked) where T : Core.IListedItem
        {
            var outcome = picked.Outcome;
            if (outcome == null) return;
            if (taken != null && taken.Length > 0)
            {
                var missing = await System.Threading.Tasks.Task.Run(() =>
                {
                    // Keep the lookup bounded by the queue, even if a folder held millions of files.
                    var waiting = new HashSet<string>(taken.Select(item => item.Path), list.Comparer);
                    var folders = new HashSet<string>(taken.Where(item => item.IsFolder).Select(item => item.Path), list.Comparer);
                    foreach (string path in restored)
                    {
                        if (waiting.Remove(path)) folders.Remove(path);
                        else if (folders.Count > 0)
                            for (string dir = Core.FileTree.Above(path); dir != null; dir = Core.FileTree.Above(dir))
                                if (folders.Remove(dir)) waiting.Remove(dir);
                        if (waiting.Count == 0) break;
                    }
                    var items = Array.FindAll(taken, item => !waiting.Contains(item.Path));
                    foreach (var gone in NoLongerThere(items)) waiting.Add(gone.Path);
                    return waiting;
                });
                if (picked.Outcome != outcome) return;
                foreach (var item in taken)
                    if (!missing.Contains(item.Path) && !list.ContainsKey(item.Path)) list.Add(item.Path, item);
            }
            picked.Refresh();
        }

        /// <summary>Those of the items that are no longer where they were.  A drive or share that went away does not answer
        /// for its items: they count as there.</summary>
        /// <param name="there">Given each file that is there, with what the drive says of it.</param>
        /// <param name="within">After so many milliseconds the files not looked at yet count as there; 0 looks at them all.</param>
        internal static T[] NoLongerThere<T>(T[] items, Action<int, System.IO.FileInfo> there = null, int within = 0) where T : Core.IPickedItem
        {
            var gone = new bool[items.Length];
            var watch = System.Diagnostics.Stopwatch.StartNew();
            void Look(int i)
            {
                if (within > 0 && watch.ElapsedMilliseconds > within && !items[i].IsFolder) return;
                try
                {
                    var now = new System.IO.FileInfo(Core.Organize.Organizer.Long(items[i].Path));
                    gone[i] = (int)now.Attributes == -1;
                    if (!gone[i] && (now.Attributes & System.IO.FileAttributes.Directory) == 0) there?.Invoke(i, now);
                }
                catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException) { }
            }
            if (items.Length < 64) for (int i = 0; i < items.Length; i++) Look(i);
            else System.Threading.Tasks.Parallel.For(0, items.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 8 }, Look);
            var answers = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            return items.Where((item, i) =>
            {
                if (!gone[i]) return false;
                string root = CopyView.RootOf(item.Path);
                if (!answers.TryGetValue(root, out bool there)) answers[root] = there = root.Length > 0 && System.IO.Directory.Exists(root);
                return there;
            }).ToArray();
        }

        /// <summary>The menu item that takes the rows picked off the list.</summary>
        public static MenuItem RemoveItem(Action remove)
        {
            var icon = new Path { Data = Visuals.Icon("IcClose"), Width = 14, Height = 14, Stretch = Stretch.Uniform };
            icon.SetResourceReference(Shape.FillProperty, "Text2");   // (the menu may outlive a change of theme)
            var item = new MenuItem { Header = Words.Get("Remove from list"), InputGestureText = "Del", Icon = icon };
            item.Click += (s, e) => remove();
            return item;
        }

        /// <summary>A right-click on a row that is not picked picks it alone first, as File Explorer does.  False on
        /// no row (the headers, the empty space below): no menu then.</summary>
        public static bool PickRowAt(ListBox list, ContextMenuEventArgs e)
        {
            if (!list.IsEnabled) return false;
            bool any = list is RangeList ranges ? ranges.PickedCount > 0 : list.SelectedItem != null;
            if (e.CursorLeft < 0 && e.CursorTop < 0 && any && e.OriginalSource == list) return true;
            var row = e.OriginalSource is System.Windows.DependencyObject hit ? ItemsControl.ContainerFromElement(list, hit) as ListBoxItem : null;
            if (row == null) return false;
            if (row is RangeItem item)
            {
                if (!item.IsPicked) ((RangeList)list).PickOne(((RangeList)list).PlaceOf(item));
            }
            else if (!row.IsSelected)
            {
                list.UnselectAll();
                row.IsSelected = true;
            }
            return true;
        }

        /// <summary>
        /// The page's own action, first in its list's menu: a right-click picks the row under it, and this does to the
        /// rows picked what the button below the list does to them, in the button's words and only when the button
        /// can. It is the button's own click, so whatever the button asks first (Delete always asks) is asked here too.
        /// </summary>
        public static void OfferAction(ContextMenu menu, Button action)
        {
            var item = new MenuItem { FontWeight = FontWeights.SemiBold };
            var line = new Separator();
            item.Click += (s, e) =>
            {
                if (action.IsEnabled && action.IsVisible) action.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, action));
            };
            menu.Opened += (s, e) =>
            {
                item.Header = action.Content as string;
                item.IsEnabled = action.IsEnabled;
                line.Visibility = item.Visibility = action.IsVisible && item.Header != null ? Visibility.Visible : Visibility.Collapsed;
            };
            menu.Items.Insert(0, item);
            menu.Items.Insert(1, line);
        }

        /// <summary>Del takes the rows picked off the list, as the menu item does.</summary>
        public static void RemoveOnDel(ListView list, Action remove) => list.KeyDown += (s, e) =>
        {
            if (e.Key != Key.Delete) return;
            remove();
            e.Handled = true;
        };
#endif
    }
}
