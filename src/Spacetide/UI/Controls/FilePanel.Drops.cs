using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    // Files dragged out of the list and dropped into it: into a folder that is listed, a tab, a folder of the path, or beside the rows
    // into the folder on show.  Moved or copied by the rules File Explorer and Explore have.
    internal partial class FilePanel
    {
        const int OpensTab = 700;   // ms the files are held over a tab until it is shown

        static FilePanel _from;     // the list the files are dragged from
        readonly DropMark _mark = new DropMark();
        int _overTab = -1, _overSince;

        void AttachDrops()
        {
            DragEnter += Panel_DragOver;
            DragOver += Panel_DragOver;
            DragLeave += (s, e) =>
            {
                _mark.On(null as Border);
                _overTab = -1;
            };
            Drop += Panel_Drop;
        }

        void Drag()
        {
            if (_all?.Places != false) return;   // (a drive stays where it is)
            var paths = PickedPaths();
            if (paths.Length == 0) return;
            bool folder = One?.IsFolder == true, movable = PickedRows().All(row => Safety.WhyKept(row.Path, row.IsFolder) == null);
            if (movable && PickedFolders > 0) FolderWatch.LetGo(paths);
            _from = this;
            var places = InZip ? ZipOut.Places(paths) : paths;
            try
            {
                FileDrag.Start(Files, () => places, paths.Length == 1 ? FileTree.NameIn(paths[0]) : ToolList.Items(paths.Length, PickedFolders),
                    paths.Length == 1 ? ItemSymbol.ForPath(paths[0], folder) : ItemSymbol.Sign("IcFiles", "Text2"), movable && !InZip, InZip ? paths : null);
            }
            finally { _from = null; }
        }

#if TESTS
        internal void DragForTest() => Drag();
#endif

        /// <summary>The folder under the pointer, and what shows it.</summary>
        string Under(DragEventArgs e, out object part)
        {
            part = Into;
            var hit = e.OriginalSource as DependencyObject;
            if (hit == null) return Finds ? null : Folder;
            if (Strip.TabAt(hit) is int tab && tab >= 0)
            {
                part = Strip[tab];
                return Tabs[tab].For == null ? Tabs[tab].Path : null;
            }
            if (Way.FolderAt(hit, out int step) is { } above)
            {
                part = above;
                string folder = Folder;
                for (; step > 0; step--) folder = FolderContents.ParentOf(folder);
                return folder;
            }
            if (_columns?.PathAt(hit, out var step2) is { } beside)
            {
                part = step2;
                return beside;
            }
            if (_tree?.PathAt(hit, out var branch) is { } low)
            {
                part = branch;
                return low;
            }
            if (ListSelection.ItemAt(Files, e) is { Content: PanelRow { IsFolder: true } row } item)
            {
                part = item;
                return row.Path;
            }
            return Finds ? null : Folder;   // (results are no folder)
        }

        DragDropEffects Fate(DragEventArgs e, out string folder, out string[] paths, out object part)
        {
            folder = Under(e, out part);
            // (nothing is put into a ZIP file, and to a server only what is on a drive)
            if (FarFolder.FileOf(folder) != null && !(ServerFolder.Is(folder) && FileDrag.Own?.Zipped == null)) folder = null;
            return _mark.Fate(e, folder, out paths, _from == null || _from == this ? null : Settings.Current.CommanderDrop);
        }

        void Panel_DragOver(object sender, DragEventArgs e)
        {
            bool given = Gives(e, out string folder, out object part);
            if (!given && !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var fate = given ? folder == null ? DragDropEffects.None : DragDropEffects.Copy : Fate(e, out folder, out _, out part);
            if (e.GetPosition(Files).Y > 0) _mark.ScrollNearEdge(Files, e);
            if (fate == DragDropEffects.None) _mark.On(null as Border);
            else if (part is Control control) _mark.On(control);
            else _mark.On(part as Border);
            HoldOverTab(part as Button);
            DropPointer.Say(e, fate, Words.Get(!given && _mark.Chooses ? "Copy or move to {0}" : fate == DragDropEffects.Move ? "Move to {0}" : "Copy to {0}"), folder == null ? null : NameOf(folder), _mark.Chooses);
        }

        /// <summary>What is dragged is on no drive, such as an attachment of a mail: it can only be copied.</summary>
        bool Gives(DragEventArgs e, out string folder, out object part)
        {
            (folder, part) = (null, null);
            if (e.Data.GetDataPresent(DataFormats.FileDrop) || !GivenFiles.In(e.Data)) return false;
            folder = Under(e, out part);
            if (Wsl.ReadOnly(folder) || FarFolder.FileOf(folder) != null) folder = null;     // (nothing is put into a ZIP file, and what another program makes goes to a drive first)
            return true;
        }

        // Held over a tab the files bring it to the front, to be dropped into a folder there.
        void HoldOverTab(Button part)
        {
            int tab = part == null ? -1 : Strip.TabAt(part);
            if (tab != _overTab) (_overTab, _overSince) = (tab, Environment.TickCount);
            else if (tab >= 0 && tab != Current && unchecked(Environment.TickCount - _overSince) >= OpensTab) GoTo(tab);
        }

        void Panel_Drop(object sender, DragEventArgs e)
        {
            if (Gives(e, out string folder, out object part))
            {
                _mark.Over();
                _overTab = -1;
                e.Handled = true;
                e.Effects = folder == null ? DragDropEffects.None : DragDropEffects.Copy;
                if (folder != null) GivenFiles.Take(_main, e.Data, folder, Same(folder, Folder) ? GoTo : (Action<string>)null);
                return;
            }
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var fate = Fate(e, out folder, out var paths, out part);
            bool asks = _mark.Asks, chooses = _mark.Chooses;
            int folders = chooses ? _from.PickedFolders : 0;
            var allowed = e.AllowedEffects;
            _mark.Over();
            _overTab = -1;
            e.Handled = true;
            if (FileDrag.Own is { Zipped: { } zipped } own) (paths, own.Zipped) = (zipped, null);
            // The program the files come from is told that they are copied: a move is done here, and it is not to delete them itself.
            e.Effects = fate == DragDropEffects.None ? fate : DragDropEffects.Copy;
            if (fate == DragDropEffects.None) return;
            // (within one list a slip of the hand would move a folder)
            bool move = fate == DragDropEffects.Move, ask = move && _from == this && part is ListViewItem;
            if ((!move || asks) && FileDrag.Own == null) DropMark.Hold(paths);
            Window.GetWindow(this)?.Activate();
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (chooses && Window.GetWindow(this) is MainWindow main) DropMark.Choose(main, paths, folders, folder, NameOf(folder), allowed, chosen => Dropped?.Invoke(paths, folder, chosen, false));
                else if (asks) DropMark.Ask(paths, folder, NameOf(folder), allowed, chosen => Dropped?.Invoke(paths, folder, chosen, false));
                else Dropped?.Invoke(paths, folder, move, ask);
            }));
        }
    }
}
