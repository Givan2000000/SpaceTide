using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    // The list of folders as File Explorer's own: its rows are dragged out, files are dropped and pasted into its folders, and the keys
    // that File Explorer has for them do the same here.
    public partial class ExploreView
    {
        const int MostPicked = 5000;   // (WPF keeps an object for every row picked: more than that belong on a page with a list)

        internal const int MostOpened = 15;     // (files opened with one Enter, as many as File Explorer opens)

        void InitFiles()
        {
            Action dragged = null;
            FileDrag.Attach(TreeList, () =>
            {
                dragged();
                if (_rows.Tree is { } t && t == S.Tree && SelectedNodes(t) is List<int> nodes) FileDrag.Start(TreeList, t, nodes);
            });
            // (after the drag's own handlers: of several rows picked, the one clicked is by then picked alone)
            dragged = ListSelection.OnRowClick(TreeList, item =>
            {
                if (item is TreeRow { CanOpen: true } row && _rows.Tree == S.Tree) ActivateRow(row);
            }, follow: item => item is TreeRow row ? _rows.Follow(row) : null);
            TreeList.DragEnter += Tree_DragOver;
            TreeList.DragOver += Tree_DragOver;
            TreeList.DragLeave += (s, e) => Shade(null);
            TreeList.Drop += Tree_Drop;
        }

        // ------------------------------------------------------------------ keys

        /// <summary>The keys for the rows picked, one or several.  True when the key was one of them.</summary>
        bool OnFileKey(KeyEventArgs e)
        {
            var t = _rows.Tree;
            if (Owner is not MainWindow main || t == null || t != S.Tree) return false;
            var mods = Keyboard.Modifiers;
            if (mods == ModifierKeys.Control && e.Key == Key.V) _ = Paste();
            else return SelectedNodes(t) is List<int> { Count: > 0 } nodes && ItemMenu.OnKey(e, main, t, nodes);
            return e.Handled = true;
        }

        internal ListView Folders => TreeList;

        // Rows marked one by one with the keyboard: it goes on without them being let go.
        bool _marking;

        int KeyboardRow => Keyboard.FocusedElement is DependencyObject at && ItemsControl.ContainerFromElement(TreeList, at) is ListBoxItem row ? TreeList.ItemContainerGenerator.IndexFromContainer(row) : TreeList.SelectedIndex;

        /// <summary>Marks the row the keyboard is on, or takes its mark off, and goes on to the next.</summary>
        internal void MarkOn()
        {
            int at = KeyboardRow;
            if (at < 0 || TreeList.ItemContainerGenerator.ContainerFromIndex(at) is not ListBoxItem row) return;
            _suppress = true;   // (the chart stays where it is)
            try { row.IsSelected = !_marking || !row.IsSelected; }   // (the row the keyboard is on is chosen already: the first press keeps it)
            finally { _suppress = false; }
            _marking = true;
            UpdateFullInfo();
            KeyboardTo(at + 1);
        }

        void KeyboardTo(int place)
        {
            if (_rows.Rows.Count == 0) return;
            place = Math.Max(0, Math.Min(place, _rows.Rows.Count - 1));
            TreeList.ScrollIntoView(_rows.Rows[place]);
            TreeList.UpdateLayout();
            (TreeList.ItemContainerGenerator.ContainerFromIndex(place) as UIElement)?.Focus();
        }

        bool MarkKey(Key key)
        {
            int at = KeyboardRow, page = Math.Max(1, (int)(TreeList.ActualHeight / 26) - 2);
            if (at < 0) return _marking = false;
            switch (key)
            {
                case Key.Up: KeyboardTo(at - 1); return true;
                case Key.Down: KeyboardTo(at + 1); return true;
                case Key.PageUp: KeyboardTo(at - page); return true;
                case Key.PageDown: KeyboardTo(at + page); return true;
                case Key.Home: KeyboardTo(0); return true;
                case Key.End: KeyboardTo(int.MaxValue); return true;
                case Key.Escape:
                    _marking = false;
                    TreeList.SelectedIndex = -1;
                    TreeList.SelectedIndex = at;
                    return true;
                default: return false;
            }
        }

        internal void Unfold(bool all) => _ = ChangeDepth(all ? int.MaxValue : 0);

        internal void ToggleCharts() => SetChartPaneVisible(!Settings.Current.ExploreChartVisible);

        /// <summary>Everything in the folder of the row that has the keyboard; with none, in the folder on show.</summary>
        /// <param name="others">Only what is not chosen yet, and that alone.</param>
        internal void PickSiblings(bool others = false)
        {
            var rows = _rows.Rows;
            int at = TreeList.SelectedIndex, depth = at < 0 ? 1 : rows.DepthAt(at);
            if (rows.Count == 0) return;
            int from = Math.Max(at, 0), to = from;
            while (from > 0 && rows.DepthAt(from - 1) >= depth) from--;
            while (to + 1 < rows.Count && rows.DepthAt(to + 1) >= depth) to++;
            var places = new List<int>();
            var had = others ? new HashSet<int>(SelectedNodes(_rows.Tree) ?? new List<int>()) : null;
            for (int i = from; i <= to; i++)
                if (rows.DepthAt(i) == depth && had?.Contains(rows.NodeAt(i)) != true && rows.NodeAt(i) >= 0 && !_rows.Tree.Has(rows.NodeAt(i), NodeFlags.Virtual | NodeFlags.Metadata)) places.Add(i);
            if (places.Count > MostPicked)
            {
                (Owner as MainWindow)?.Toast(string.Format(Words.Get("{0} items are too many to select here. Show them in Largest files, or filter them first."), places.Count.ToString("N0")));
                return;
            }
            if (places.Count == 0) return;
            _suppress = true;
            try { SelectRows.Invoke(TreeList, new object[] { places.ConvertAll(i => (object)rows[i]) }); }
            finally { _suppress = false; }
            if (places.Count == 1) TreeList_SelectionChanged(null, null);
            else UpdateFullInfo();
        }

        // (one change for all of them; added to SelectedItems one by one, each is a change of its own)
        static readonly MethodInfo SelectRows = typeof(ListBox).GetMethod("SetSelectedItems", BindingFlags.Instance | BindingFlags.NonPublic);

        // ------------------------------------------------------------------ files put into a folder

        /// <summary>The folder files are pasted into: the one picked, else the one the picked file is in, else the one on show.  Null where there is none.</summary>
        string PasteFolder()
        {
            var t = S.Tree;
            if (t == null) return null;
            int node = TreeList.SelectedItems.Count == 1 && TreeList.SelectedItem is TreeRow { IsDetail: false } row && _rows.Tree == t ? row.Node : S.Folder;
            return FolderAt(t, node);
        }

        static string FolderAt(FileTree t, int node)
        {
            if (node >= 0 && node < t.Count && !t.IsDir(node)) node = t.Parent[node];
            return node < 0 || node >= t.Count || t.IsSet && node == t.Root || t.Has(node, NodeFlags.Virtual | NodeFlags.Metadata) ? null : t.GetPath(node);
        }

        internal Task Paste(string folder = null)
        {
            var main = (MainWindow)Owner;
            if ((folder ??= PasteFolder()) != null) return PasteHere.Clipboard(main, folder);
            main.Toast(Words.Get("Choose a folder to paste into."));
            return Task.CompletedTask;
        }

        (object Data, string[] Paths) _dropped;   // (asked for once: the pointer moves many times)
        Border _shade;

        /// <summary>The row files would be dropped on looks as under the pointer.</summary>
        void Shade(ListViewItem row)
        {
            var next = row?.Template?.FindName("Bd", row) as Border;
            if (next == _shade) return;
            _shade?.ClearValue(Border.BackgroundProperty);
            _shade = next;
            next?.SetResourceReference(Border.BackgroundProperty, "HoverOverlay");
        }

        /// <summary>Where the files under the pointer would go, and how: as File Explorer has it, moved on the same drive, copied to another;
        /// Ctrl copies, Shift moves.</summary>
        DragDropEffects Fate(DragEventArgs e, out string folder, out string[] paths, out ListViewItem row)
        {
            folder = null;
            paths = null;
            row = ListSelection.ItemAt(TreeList, e);
            var t = _rows.Tree;
            if (t == null || t != S.Tree || !e.Data.GetDataPresent(DataFormats.FileDrop) || row?.Content is not TreeRow { IsDetail: false } at || (folder = FolderAt(t, at.Node)) == null) return DragDropEffects.None;
            if (!ReferenceEquals(_dropped.Data, e.Data)) _dropped = (e.Data, FileDrag.Own?.Paths ?? FileDrop.Read(e.Data) ?? Array.Empty<string>());
            paths = _dropped.Paths;
            return Fate(paths, folder, e.AllowedEffects, (e.KeyStates & DragDropKeyStates.ControlKey) != 0, (e.KeyStates & DragDropKeyStates.ShiftKey) != 0);
        }

        internal static DragDropEffects Fate(string[] paths, string folder, DragDropEffects allowed, bool ctrl, bool shift)
        {
            if (paths.Length == 0 || ctrl && shift || paths.Any(path => PathScope.IsUnder(folder, path))) return DragDropEffects.None;   // (a folder into itself)
            bool move = shift || !ctrl && string.Equals(Actions.DriveOf(paths[0]), Actions.DriveOf(folder), StringComparison.OrdinalIgnoreCase);
            // (there already: to be moved there changes nothing)
            if (move && paths.All(path => string.Equals(FileTree.FolderOf(path).TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) return DragDropEffects.None;
            var wanted = move ? DragDropEffects.Move : DragDropEffects.Copy;
            return (allowed & wanted) != 0 ? wanted : shift ? DragDropEffects.None : allowed & DragDropEffects.Copy;
        }

        void Tree_DragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var fate = Fate(e, out string folder, out _, out var row);
            ScrollNearEdge(e);
            Shade(fate == DragDropEffects.None ? null : row);
            // (beside the rows, files are shown where they are: the window's own answer)
            if (row == null && FileDrag.Own == null) return;
            DropPointer.Say(e, fate, Words.Get(fate == DragDropEffects.Move ? "Move to {0}" : "Copy to {0}"), folder == null ? null : ShortName(folder));
        }

        int _scrolledAt;

        // A list longer than its place goes on while the files are held at its edge.
        void ScrollNearEdge(DragEventArgs e)
        {
            const double edge = 22;   // (the names of the columns stand above the rows)
            double y = e.GetPosition(TreeList).Y;
            int way = y < edge * 2 ? -1 : y > TreeList.ActualHeight - edge ? 1 : 0;
            if (way == 0 || unchecked(Environment.TickCount - _scrolledAt) < 60) return;
            _scrolledAt = Environment.TickCount;
            if (GridColumns.ScrollOf(TreeList) is not { } scroll) return;
            if (way < 0) scroll.LineUp();
            else scroll.LineDown();
        }

        void Tree_Drop(object sender, DragEventArgs e)
        {
            var fate = Fate(e, out string folder, out var paths, out var row);
            Shade(null);
            _dropped = default;
            if (row == null && FileDrag.Own == null) return;
            e.Handled = true;
            bool own = FileDrag.Own != null;
            // The program the files come from is told that they are copied: a move is done here, and it is not to delete them itself.
            e.Effects = fate == DragDropEffects.None ? fate : DragDropEffects.Copy;
            if (fate == DragDropEffects.None) return;
            Owner?.Activate();   // (the window that copies may come to the front only from the one in front)
            Dispatcher.BeginInvoke(new Action(() => Put(paths, folder, fate == DragDropEffects.Move, own)));
        }

        /// <param name="ask">Dragged here from this very list, where a slip of the hand would move a folder.</param>
        internal void Put(string[] paths, string folder, bool move, bool ask)
        {
            if (Owner is not MainWindow { IsClosed: false } main) return;
            if (ask && move && !Dialogs.Confirm(main, string.Format(Words.Get("Move to {0}"), ShortName(folder)), folder, Words.Get("Move"), paths: paths)) return;
            if (PasteHere.Takes) _ = PasteHere.Give(main, paths, folder, move);
            else main.CopyTo(paths, folder, move);
        }
    }
}
