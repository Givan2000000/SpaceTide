using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // Files dragged over the window, from File Explorer or from a list of its own, and what is pasted on a page. A page with a list takes
    // them on its list (QueueList, RenameView), and a folder in Explore or Files takes them in. Every other page is about places: it goes to
    // where they are, in its own way (LookAt). A page's name opens the page.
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
                if (page != _current && UseOf(page, DropPointer.Paths(e.Data)).What != null) _tabOpens.Start();
            }
            page ??= files && InPage(e) ? _current : null;
            var use = page == null || FromHere(page) ? default : UseOf(page, DropPointer.Paths(e.Data));
            DropPointer.Say(e, use.What == null ? DragDropEffects.None : Offered(e, EffectOf(page)), use.What, use.Where);
        }

        bool InPage(DragEventArgs e) => V.Seen(e.OriginalSource) is { } at && (at == HostInUse || HostInUse.IsAncestorOf(at));

        /// <summary>What the program that gives the files lets be done with them: this, else to copy them (nothing is copied when they are only shown).</summary>
        internal static DragDropEffects Offered(DragEventArgs e, DragDropEffects wanted) => (e.AllowedEffects & wanted) != 0 ? wanted : e.AllowedEffects & DragDropEffects.Copy;

        static bool TakesOnList(string page) => page is "rename" or "copy" or "delete";

        static DragDropEffects EffectOf(string page) => TakesOnList(page) ? DragDropEffects.Copy : DragDropEffects.Link;

        /// <summary>Dragged from this very page: a slip of the hand is not to change what it shows.  Files in a ZIP file are nowhere to go to.</summary>
        bool FromHere(string page) => FileDrag.Own is { } own && !TakesOnList(page) &&
            (own.Zipped != null || page == _current && FileDrag.From != null && FileDrag.From.IsDescendantOf(HostInUse));

        /// <summary>What a page does with files dropped on it or pasted there, as the pointer says it; nothing for a page that has no use for them now.</summary>
        (string What, string Where) UseOf(string page, string[] paths) => page switch
        {
            null => default,
            "rename" when _views.TryGetValue(page, out var names) && ((RenameView)names).Running => default,
            "rename" or "copy" or "delete" => (Words.Get("Add to the list"), null),
            "home" when IsOneDrive(paths) => (Words.Get("Show in {0}"), NameOf(page)),
            "home" or "explore" => (Words.Get("Show in Disk usage"), null),
            "commander" or "files" or "types" or "changes" or "drives" or "apps" or "log" or "scans" or "errors" => (Words.Get("Show in {0}"), NameOf(page)),
            "dupes" when !_views.TryGetValue(page, out var finds) || ((DuplicatesView)finds).TakesLocations => (Words.Get("Look for duplicates here"), null),
            "recover" when !_views.TryGetValue(page, out var restores) || ((RecoverView)restores).TakesLocations => (Words.Get("Look for deleted files here"), null),
            "clean" => (Words.Get("Look for project build folders here"), null),
            _ => default
        };

        static bool IsOneDrive(string[] paths) => paths.Length == 1 && ScanSet.IsDriveRoot(paths[0]);

        void FilesDropped(object sender, DragEventArgs e)
        {
            e.Handled = true;
            _tabOpens.Stop();
            _tabUnder = null;
            string page = TabUnder(e, out _) ?? (InPage(e) ? _current : null);
            if (page == null || BusyOverlay.IsVisible || FromHere(page) || FileDrop.Read(e.Data) is not { Length: > 0 } paths || UseOf(page, paths).What == null) return;
            e.Effects = Offered(e, EffectOf(page));
            Activate();   // (a question about the files is not to stand behind the window they come from)
            // (the program they come from waits until this returns)
            Dispatcher.BeginInvoke(new Action(() => TakeFiles(page, paths)));
        }

        // ------------------------------------------------------------------ pasted

        /// <summary>The pages that go to what is pasted. On those with a list it is added there, and in Explore and File manager copied files go into the folder.</summary>
        bool GoesToPasted => InUse is not (RenameView or CopyView or DeleteFilesView or ExploreView or CommanderView) && UseOf(_current, Array.Empty<string>()).What != null;

        bool PasteOnPage(bool typing)
        {
            if (V.ClipboardPaths(typing) is not { Length: > 0 } paths) return false;
            TakeFiles(_current, paths);
            return true;
        }

        /// <summary>In Explore and File manager the paths copied as text lead to where they are. False where files are copied themselves, or anything else.</summary>
        internal bool GoToCopied()
        {
            if (V.ClipboardPathNames() is not { } paths) return false;
            TakeFiles(InUse is CommanderView ? "commander" : "explore", paths);
            return true;
        }

        // ------------------------------------------------------------------ taken

        /// <summary>A folder in a panel of Commander: in a tab of its own, unless one shows it already.</summary>
        internal void ShowInCommander(string folder, params string[] items)
        {
            ShowView("commander");
            GetView<CommanderView>("commander").Take(folder, items);
        }

        /// <summary>Files, folders and drives given to a page: dropped on it or on its name, pasted there, or sent by a menu.</summary>
        /// <param name="move">What Copy / Move is to do with them; null: as it is set there.</param>
        internal async void TakeFiles(string page, string[] paths, bool? move = null)
        {
            if (IsClosed || paths.Length == 0) return;
            if (!TakesOnList(page))
            {
                await LookAt(page, paths);
                return;
            }
            var copying = page == "copy" ? TransferForSelection() : null;   // (one of its own while another copies)
            var deleting = page == "delete" ? DeletionForSelection() : null;
            ShowView(page);
            if (move != null) copying?.Move(move.Value);
            if (page == "rename") GetView<RenameView>(page).TakeDropped(paths);
            else if (copying != null) await copying.AddPaths(paths);
            else await deleting.AddPaths(paths);
        }

        int _looking;

        /// <summary>A page about places goes to these: a file stands for the folder it is in, except where it is the file itself that is looked for.</summary>
        async Task LookAt(string page, string[] paths)
        {
            if (page is "log" or "scans" or "errors")
            {
                // (also of what is gone since)
                ShowView(page);
                GetView<LogView>(page).ShowPaths(paths);
                return;
            }
            int request = ++_looking;
            var found = await Task.Run(() => Spots.Find(paths, nearest: page == "recover"));
            if (IsClosed || request != _looking) return;
            if (found.Missing != null) Toast(string.Format(Words.Get("Could not open {0} (access denied or not found)."), found.Missing), kind: NoteKind.Problem);
            if (found.Folders.Length == 0) return;
            string target = ScanSet.Canonical(found.Folders);
            switch (page)
            {
                case "home" when IsOneDrive(found.Folders):
                case "files" or "types" or "changes":
                    await OpenLocations(page, target);
                    break;
                case "home" or "explore":
                    // several at once: the folder they are in, or all of their places where that is not one
                    if (paths.Length == 1) await OpenExplorerItem(found.Items[0]);
                    else await OpenLocations("explore", found.Parent ?? target);
                    break;
                case "commander":
                    string folder = found.Parent ?? found.Folders[0];
                    var names = found.Items.Where(item => string.Equals(FileTree.Above(item), folder, StringComparison.OrdinalIgnoreCase)).Select(FileTree.NameIn).ToArray();
                    if (InUse is CommanderView { Current: var panel })
                    {
                        panel.Open(folder, names.FirstOrDefault());
                        panel.PickSoon(names);
                        panel.ToList();
                    }
                    else ShowInCommander(folder, names);
                    break;
                case "dupes":
                    ShowView(page);
                    GetView<DuplicatesView>(page).AddLocations(found.Folders);
                    break;
                case "recover":
                    ShowView(page);
                    GetView<RecoverView>(page).LookIn(target, found.Gone);
                    break;
                case "drives":
                    target = await Task.Run(() => ScanSet.Canonical(found.Folders.Select(folder => VolumeInfo.GetVolumeRoot(Safety.RealPath(folder) ?? folder))));
                    if (IsClosed || request != _looking) return;
                    ShowView(page);
                    GetView<DrivesView>(page).ShowDrives(target);
                    break;
                case "apps":
                    ShowView(page);
                    await GetView<AppsView>(page).ShowAppsAt(found.Items, target);
                    break;
                case "clean":
                    ShowView(page);
                    await GetView<CleanupView>(page).FindProjectsIn(target);
                    break;
            }
        }
    }

    /// <summary>Where files, folders and drives are that were dropped on a page about places, or pasted there.</summary>
    sealed class Spots
    {
        const int Many = 256;

        /// <summary>The folders and drives among them, and for each file the folder it is in.</summary>
        internal string[] Folders;
        /// <summary>Those that are there, a shortcut to a folder as that folder.</summary>
        internal string[] Items;
        /// <summary>The one folder all of several are in; null where there is none.</summary>
        internal string Parent;
        /// <summary>The first that is not there, or cannot be looked at.</summary>
        internal string Missing;
        /// <summary>The name of the one that was asked for and is gone.</summary>
        internal string Gone;

        /// <param name="nearest">Of what is gone, the nearest folder that is still there.</param>
        internal static Spots Find(string[] paths, bool nearest = false)
        {
            var (folders, items, spots) = (new List<string>(), new List<string>(), new Spots());
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string folder) { if (seen.Add(folder)) folders.Add(folder); }
            if (paths.Length > 1 && FileTree.Above(paths[0]) is { } above && Array.TrueForAll(paths, path => string.Equals(FileTree.Above(path), above, StringComparison.OrdinalIgnoreCase))) spots.Parent = above;
            // (a selection of many is one folder's, which is all most pages need to know)
            if (paths.Length > Many && spots.Parent != null)
            {
                Add(spots.Parent);
                items.AddRange(paths);
            }
            else foreach (string path in paths)
                try
                {
                    string full = CopyPlan.Full(path);
                    if (!Core.Scanning.WslSessions.CanRead(full)) { spots.Missing ??= path; continue; }
                    if (Shortcut.Is(full) && Shortcut.TargetOf(full) is { } target && Core.Scanning.WslSessions.CanRead(target) && Directory.Exists(target)) full = target;
                    var attributes = File.GetAttributes(Organizer.Long(full));
                    items.Add(full);
                    Add((attributes & FileAttributes.Directory) != 0 ? full : FileTree.Above(full));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    string at = nearest ? path : null;
                    while (at != null && (!Core.Scanning.WslSessions.CanRead(at) || !Directory.Exists(at))) at = FileTree.Above(at);
                    if (at == null) spots.Missing ??= path;
                    else
                    {
                        Add(at);
                        if (paths.Length == 1) spots.Gone = FileTree.NameIn(path.TrimEnd('\\'));
                    }
                }
            (spots.Folders, spots.Items) = (folders.ToArray(), items.ToArray());
            return spots;
        }
    }
}
