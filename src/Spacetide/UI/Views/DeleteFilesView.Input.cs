using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using static Spacetide.Core.FileErasure;

namespace Spacetide.UI.Views
{
    internal partial class DeleteFilesView
    {
        internal string SearchLocation { get; private set; }

        async void Add_Click(object sender, RoutedEventArgs e)
        {
            if (_adding || _stop != null) return;
            var choice = ScanSetDialog.AddItems(_main, SearchLocation, _queue.Values.Select(item => item.Path), deleting: true);
            if (!choice.Show()) return;
            var added = choice.Search.Result;
            if (choice.Search.Source.Length > 0) SearchLocation = choice.Search.Source;
            // Items of a scan are taken as that has them. Paths no scan holds, and those that were typed, are read on the disk.
            var picks = added.Scanned.SelectMany(part => part.Nodes.Select(node => (part.Tree, part.Version, Node: node))).ToList();
            if (picks.Count > 0)
                await AddCore(picks, item => item.Tree.GetPath(item.Node), (item, path, stop) =>
                {
                    if (item.Tree.Version != item.Version || !item.Tree.IsAlive(item.Node))
                        throw new IOException(Words.Get("This item changed since the scan. Select it again."));
                    return InspectSelection(item.Tree, item.Node, path);
                });
            if (added.Items.Length > 0) await AddPaths(added.Items, added.Folders);
        }

        // A listed item as the disk has it now, reviewed as when it was added by its path.
        static IPickedItem Look(IPickedItem item, ScanProgress progress, CancellationToken stop) =>
            ReviewUnlessFolder(item.Path) ?? ReviewFolder(item.Path, progress: progress, stop: stop);

        /// <summary>A listed folder as a scan has it now; null where none does, or not as it is on the disk.</summary>
        static IPickedItem FromScan(IPickedItem folder)
        {
            var tree = ToolFileSource.FindIndexed(folder.Path, null, out int[] roots);
            if (tree == null || roots.Length != 1 || roots[0] == tree.Root) return null;
            try { return PreviewFolder(tree, roots[0], tree.GetPath(roots[0])); }
            catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException) { return null; }
        }

        public bool CanRefresh => Picked.CanCheck;
        public string RefreshTip => Picked.CheckTip;
        public void Refresh() => Picked.Check(_main);

        internal bool OnKey(Key key, ModifierKeys mods, bool typing) => Picked.OnKey(key, mods, typing);

        internal Task AddSelection(FileTree tree, IEnumerable<int> nodes) =>
            AddCore(nodes, n => (uint)n < (uint)tree.Count ? tree.GetPath(n) : null, (n, path, _) => InspectSelection(tree, n, path));

        static Target InspectSelection(FileTree tree, int n, string path)
        {
            if (path != null && tree.IsDir(n)) return PreviewFolder(tree, n, path);
            if (!Safety.CanDelete(tree, n, path, out string reason)) throw new IOException(reason);
            return FileErasure.FromScan(tree, n, path);
        }

        /// <summary>The folder on the disk that is counted now, and what counts it.</summary>
        sealed class Counted
        {
            internal readonly string Path;
            internal readonly ScanProgress Progress;
            internal Counted(string path, WorkPause pause) => (Path, Progress) = (path, new ScanProgress { Pause = pause });
        }

        Counted _counted;

        internal Task AddPaths(string[] paths, string[] selectedFolders = null)
        {
            // An indexed folder in a mixed selection gets the same preview and final review as a search pick.
            var previews = new Dictionary<string, (FileTree Tree, int Node)>(StringComparer.Ordinal);
            var folders = selectedFolders == null ? null : new HashSet<string>(selectedFolders, StringComparer.OrdinalIgnoreCase);
            if (folders != null)
                foreach (var path in folders)
                {
                    var tree = ToolFileSource.FindIndexed(path, null, out var roots);
                    if (tree != null && roots[0] != tree.Root && tree.GetPath(roots[0]) == path)
                        previews[path] = (tree, roots[0]);
                }
            var one = new object();
            var input = new List<string>(paths);
            return AddCore(input, path => path, (_, path, stop) =>
            {
                bool? selected = folders?.Contains(path);
                if (selected != true && path?.Length > 3)
                {
                    var file = ReviewUnlessFolder(path);
                    if (file != null) return file;
                    if (selected == false) throw new IOException(Words.Get("An item changed. Select it again.") + " " + path);
                }
                else
                {
                    CheckLocalPath(path);
                    if (previews.TryGetValue(path, out var pick))
                        try { return InspectSelection(pick.Tree, pick.Node, path); }
                        catch (IOException) { }   // (not as that scan has it: then it is what the disk says)
                    if (selected == false || (File.GetAttributes(Organizer.Long(path)) & FileAttributes.Directory) == 0)
                        throw new IOException(Words.Get("An item changed. Select it again.") + " " + path);
                }
                lock (one)   // (each is read on all threads)
                {
                    var counted = new Counted(path, WorkPause.Current);
                    Volatile.Write(ref _counted, counted);
                    try { return ReviewFolder(path, progress: counted.Progress, stop: stop); }
                    finally { Volatile.Write(ref _counted, null); }
                }
            }, token =>
            {
                // Keep the first occurrence in drop order. Hash long paths off the window's thread.
                var seen = new HashSet<string>(input.Count, StringComparer.Ordinal);
                int n = 0;
                input.RemoveAll(path =>
                {
                    if ((n++ & 4095) == 0) token.ThrowIfCancellationRequested();
                    return !seen.Add(path);
                });
            });
        }

        async Task AddCore<T>(IEnumerable<T> candidates, Func<T, string> pathOf, Func<T, string, CancellationToken, Target> inspect,
            Action<CancellationToken> prepare = null)
        {
            if (_adding || _stop != null) { _main.Toast(Words.Get("Finish the current file operation before adding more files.")); return; }
            var items = candidates as IReadOnlyList<T> ?? (candidates as ICollection<T>)?.ToArray();
            using var stop = _reviewStop = new CancellationTokenSource();
            var pause = new WorkPause();
            BusyCard busy = null;
            string folder = null;
            int looked = 0, skipped = 0;
            long files = 0, subfolders = 0;
            bool denied = false;
            var errors = new List<(string Path, bool Folder, string Why)>();
            void Show()
            {
                if (stop.IsCancellationRequested || _main.IsClosed || busy != null && pause.Paused) return;
                if (busy == null)
                {
                    busy = _main.ShowBusy("delete", Words.Get("Adding items to delete"), stop.Cancel, Words.Get("Stop"), holdsResults: false, pause: pause, prepares: true, transfer: this);
                    Picked.SayAdding(true);
                }
                var reading = Volatile.Read(ref _counted);
                string at = reading?.Path ?? Volatile.Read(ref folder);
                int done = Volatile.Read(ref looked);
                string lines = BusyCard.Line(Words.Get("Items checked"), items == null ? done.ToString("N0") : string.Format(Words.Get("{0} of {1}"), done.ToString("N0"), items.Count.ToString("N0")));
                if (at != null)
                    lines += "\n" + BusyCard.Line(Words.Get("Contents"), CountLabel(Interlocked.Read(ref files) + (reading == null ? 0 : Interlocked.Read(ref reading.Progress.Files)), "file", "files") + ", " +
                        CountLabel(Interlocked.Read(ref subfolders) + (reading == null ? 0 : Interlocked.Read(ref reading.Progress.Dirs)), "folder", "folders")) +
                        "\n" + BusyCard.Line(Words.Get("Folder"), at);
                // (of a few, one may be a folder that takes longer than all the others: how far it is nobody knows)
                busy.Update(null, items?.Count >= 20 ? (double)done / items.Count : -1, lines);
            }

            Target Look(T item)
            {
                pause.Wait(stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                string path = pathOf(item);
                try
                {
                    var target = inspect(item, path, stop.Token);
                    if (target.IsFolder)
                    {
                        Interlocked.Add(ref files, target.FileCount);
                        Interlocked.Add(ref subfolders, target.SubfolderCount);
                        Volatile.Write(ref folder, path);
                    }
                    return target;
                }
                catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is UnauthorizedAccessException ||
                    ex is ArgumentException || ex is ScanException)
                {
                    lock (errors)
                    {
                        skipped++;
                        denied |= Elevation.Lacks(ex);
                        if (errors.Count < 100) errors.Add((path, path != null && Directory.Exists(path), ex is Win32Exception { NativeErrorCode: 2 or 3 } ? Actions.NotFound(path) : CopyStatus.Sentence(ex.Message)));
                    }
                    return null;
                }
                finally { Interlocked.Increment(ref looked); }
            }

            _adding = true;
            IsEnabled = false;
            var (watch, rules) = (System.Diagnostics.Stopwatch.StartNew(), IgnoredPaths.Current);
            int firstNew = -1;
            try
            {
                Target[] added;
                using (CopyView.Every(200, Show))
                    added = await Task.Run(() => WorkPause.Run(pause, () =>
                    {
                        prepare?.Invoke(stop.Token);
                        Target[] made;
                        if (items == null || items.Count < 64) made = (items ?? candidates).Select(Look).ToArray();
                        else
                        {
                            made = new Target[items.Count];
                            int workers = prepare != null && made.Length >= QueueList.Many ? 6 : 8;
                            var options = new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = stop.Token };
                            if (made.Length < QueueList.Many) Parallel.For(0, made.Length, options, i => made[i] = Look(items[i]));
                            else Parallel.For(0, made.Length, options, () => (string)null, (i, state, folderName) =>
                            {
                                var item = Look(items[i]);
                                item?.ShareFolder(ref folderName);
                                made[i] = item;
                                return folderName;
                            }, _ => { });
                        }
                        pause.Wait(stop.Token);
                        if (skipped == 0) return made;
                        var checkedItems = new Target[made.Length - skipped];
                        int next = 0;
                        foreach (var item in made)
                            if (item != null) checkedItems[next++] = item;
                        return checkedItems;
                    }), stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                if (skipped > 0) Picked.ShowLeftOut(errors, skipped, denied, _main);
                else Picked.Missing.Visibility = Visibility.Collapsed;
                // (the card stays until the list is there)
                firstNew = await Picked.Grow(added, () =>
                {
                    stop.Token.ThrowIfCancellationRequested();
                    foreach (var item in added) _queue[item.Key] = item;
                }, watch);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                if (!_main.IsClosed) _main.Toast(Words.Get("Stopped. No items were added."));
            }
            catch (Exception ex)
            {
                busy?.Dispose();
                busy = null;
                if (!_main.IsClosed) Dialogs.Info(_main, Words.Get("Could not add this selection"), CopyStatus.Sentence(ex.Message));
            }
            finally
            {
                busy?.Dispose();
                _reviewStop = null;
                _adding = false;
                IsEnabled = true;
                if (rules != IgnoredPaths.Current && !_main.IsClosed) ExclusionsChanged();
                Picked.SayAdding(false);
                UpdateBar();
            }
            Picked.KeysToNew(firstNew);
        }
    }
}
