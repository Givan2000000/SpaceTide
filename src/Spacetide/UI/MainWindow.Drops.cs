using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // Files dragged over the window, from File Explorer or from a list of its own: a page with a list takes them on its list (QueueList,
    // RenameView), a folder in Explore takes them in, Explore and Overview open where they are, and a page's name opens the page.
    public partial class MainWindow
    {
        const int OpensAfter = 600;   // ms the files stand still over a page's name before it opens, as a folder does in File Explorer
        readonly DispatcherTimer _tabOpens = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(OpensAfter) };
        RadioButton _tabUnder;

        void TakeDrops()
        {
            AllowDrop = true;
            DragEnter += FilesOver;
            DragOver += FilesOver;
            DragLeave += (s, e) =>
            {
                _tabUnder = null;
                _tabOpens.Stop();
            };
            Drop += FilesDropped;
            DropPointer.Attach(this);
            _tabOpens.Tick += (s, e) =>
            {
                _tabOpens.Stop();
                if (_tabUnder is { IsLoaded: true, IsEnabled: true } tab) tab.IsChecked = true;
            };
            SourceInitialized += (s, e) => Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => { if (!IsClosed) AdminDrop.Allow(this); }));
        }

        /// <summary>The page whose name is under the pointer.</summary>
        string TabUnder(RoutedEventArgs e, out RadioButton tab)
        {
            tab = null;
            for (var at = e.OriginalSource as DependencyObject; at != null && at != this && tab == null; at = FileDrag.Above(at)) tab = at as RadioButton;
            var found = tab;
            return tab == null ? null : _navMap.FirstOrDefault(entry => entry.Value == found).Key;
        }

        void FilesOver(object sender, DragEventArgs e)
        {
            bool files = e.Data.GetDataPresent(DataFormats.FileDrop) && !BusyOverlay.IsVisible;
            RadioButton tab = null;
            string page = files ? TabUnder(e, out tab) : null;
            if (_tabUnder != tab)
            {
                _tabUnder = tab;
                _tabOpens.Stop();
                if (page is "home" or "explore" or "rename" or "copy" or "delete" && page != _current) _tabOpens.Start();
            }
            page ??= files && InPage(e) ? _current : null;
            if (page == "rename" && _views.TryGetValue(page, out var names) && ((RenameView)names).Running) DropPointer.Say(e, DragDropEffects.None);
            else if (page is "rename" or "copy" or "delete") DropPointer.Say(e, DragDropEffects.Copy, Words.Get("Add to the list"));
            else if (page is "home" or "explore" && files && FileDrag.Own == null) DropPointer.Say(e, Offered(e, DragDropEffects.Link), Words.Get("Show in Explore"));
            else DropPointer.Say(e, DragDropEffects.None);
        }

        bool InPage(DragEventArgs e) => V.Seen(e.OriginalSource) is { } at && (at == ViewHost || ViewHost.IsAncestorOf(at));

        /// <summary>What the program that gives the files lets be done with them: this, else to copy them (nothing is copied when they are only shown).</summary>
        static DragDropEffects Offered(DragEventArgs e, DragDropEffects wanted) => (e.AllowedEffects & wanted) != 0 ? wanted : e.AllowedEffects & DragDropEffects.Copy;

        void FilesDropped(object sender, DragEventArgs e)
        {
            e.Handled = true;
            _tabOpens.Stop();
            _tabUnder = null;
            string page = TabUnder(e, out _) ?? (InPage(e) ? _current : null);
            if (BusyOverlay.IsVisible || FileDrop.Read(e.Data) is not { Length: > 0 } paths) return;
            if (page is not ("rename" or "copy" or "delete") && (page is not ("home" or "explore") || FileDrag.Own != null)) return;
            e.Effects = page is "home" or "explore" ? Offered(e, DragDropEffects.Link) : DragDropEffects.Copy;
            Activate();   // (a question about the files is not to stand behind the window they come from)
            // (the program they come from waits until this returns)
            Dispatcher.BeginInvoke(new Action(() => TakeFiles(page, paths)));
        }

        /// <summary>Files given to a page by its name in the title row.</summary>
        internal async void TakeFiles(string page, string[] paths)
        {
            if (IsClosed) return;
            if (page is "home" or "explore")
            {
                // several at once: the folder they are in
                string at = paths.Length == 1 ? paths[0] : FileTree.Above(paths[0]) ?? paths[0];
                await OpenExplorerItem(at);
                return;
            }
            var copying = page == "copy" ? TransferForSelection() : null;   // (one of its own while another copies)
            ShowView(page);
            if (page == "rename") GetView<RenameView>(page).TakeDropped(paths);
            else if (copying != null) await copying.AddPaths(paths);
            else await GetView<DeleteFilesView>(page).AddPaths(paths);
        }
    }
}
