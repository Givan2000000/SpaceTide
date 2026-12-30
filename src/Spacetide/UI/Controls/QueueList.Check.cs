using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    // Refresh and F5 on the pages with such a list: every listed item is looked at again. What changed is taken
    // over, what is gone stays, marked, until it is taken off, and nothing is done with it.
    partial class QueueList
    {
        Func<IPickedItem, ScanProgress, CancellationToken, IPickedItem> _look;
        Func<IPickedItem, IPickedItem> _known;
        Func<IPickedItem, FileTree, int, IPickedItem> _from;
        Action<PickedItems, IPickedItem[], CancellationToken> _readFiles;
        Action<bool> _busy = busy => { };
        Action<IPickedItem[], IPickedItem[]> _put;
        CopyView _transfer;
        CancellationTokenSource _checking;
        bool _takeAll;
        string _page;

        /// <param name="look">The item as the disk has it now; it throws where it is not there or cannot be read. Called from several threads.</param>
        /// <param name="busy">The page's own word that its list is being worked on.</param>
        /// <param name="takeAll">What was looked at replaces the listed item even where nothing shown is different: a review is what a deletion goes by.</param>
        /// <param name="known">A folder of unknown size as an open scan knows it, null where none does: given where a folder is listed before it is counted.</param>
        /// <param name="from">A folder as a scan has it that was brought up to date a moment ago, for one too large to be listed again.</param>
        internal void CheckWith(Func<IPickedItem, ScanProgress, CancellationToken, IPickedItem> look, Action<bool> busy, CopyView transfer = null, bool takeAll = false,
            Func<IPickedItem, IPickedItem> known = null, Action<PickedItems, IPickedItem[], CancellationToken> readFiles = null,
            Func<IPickedItem, FileTree, int, IPickedItem> from = null)
        {
            (_readFiles, _from) = (readFiles, from);
            (_look, _busy, _transfer, _takeAll, _known) = (look, busy, transfer, takeAll, known);
            AppState.I.FilesChanged += Touched;
        }

        internal bool CanCheck => WhyNoCheck() == null;
        internal string CheckTip => WhyNoCheck() ?? Words.Get("Refresh the list") + " (F5)";

        string WhyNoCheck() => _outcome != null ? Words.Get("Go back to the list first.") : _locked || !_canAdd() ? Words.Get("Wait until the current task is done.")
            : Total == 0 ? ToolList.NothingToCheck : null;

        /// <summary>The page is closed.</summary>
        internal void StopCheck()
        {
            _closed = true;
            AppState.I.FilesChanged -= Touched;
            _checking?.Cancel();
            StopReading();
        }

        // What works on the list reads the folders itself, and is not to share the drive with this.
        void StopReading()
        {
            _counting?.Cancel();
            _takingIn?.Cancel();
        }

        internal async void Check(MainWindow main)
        {
            if (!CanCheck) return;
            using var stop = _checking = new CancellationTokenSource();
            var pause = new WorkPause();
            var progress = new ScanProgress { Pause = pause };
            string title = Words.Get("Refreshing the list"), folder = null;
            var items = _items;
            int looked = 0;
            bool went = false;
            BusyCard card = null;
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(240) };
            timer.Tick += (s, e) =>
            {
                if (stop.IsCancellationRequested || main.IsClosed || card != null && pause.Paused) return;
                card ??= main.ShowBusy(_page, title, stop.Cancel, Words.Get("Stop"), holdsResults: false, pause: pause, transfer: _transfer, prepares: true);
                int done = Volatile.Read(ref looked);
                string now = Volatile.Read(ref folder), lines = BusyCard.Line(Words.Get("Items checked"), string.Format(Words.Get("{0} of {1}"), done.ToString("N0"), items.Count.ToString("N0")));
                long files = Interlocked.Read(ref progress.Files);
                if (now != null) lines += "\n" + BusyCard.Line(Words.Get("Folder"), now);
                if (now != null && files > 0) lines += "\n" + BusyCard.Line(Words.Get("Files checked"), files.ToString("N0"));
                card.Update(null, (double)done / items.Count, lines);
            };
            _busy(true);
            Locked = true;
            timer.Start();
            var quick = _from == null ? null : new QuickLook(MainWindow.QuickScans(), _look, _from);
            try
            {
                var (newlyGone, old, fresh) = await Task.Run(() => WorkPause.Run(pause, () => LookAtAll(items, progress, stop.Token, () => Interlocked.Increment(ref looked), path => Volatile.Write(ref folder, path), quick)), stop.Token);
                timer.Stop();
                stop.Token.ThrowIfCancellationRequested();
                if (old.Length > 0) _put(old, fresh);
                went = newlyGone;
                if (!went) main.Toast(Words.Get("Checked again. The list is up to date."), kind: NoteKind.Done);
            }
            catch (OperationCanceledException) { if (!main.IsClosed) main.Toast(Words.Get("Stopped. The list was not changed.")); }
            catch (Exception ex) { if (!main.IsClosed) main.Toast(string.Format(Words.Get("The items could not be read: {0}"), CopyStatus.Reason(ex.Message)), kind: NoteKind.Failure); }
            finally
            {
                timer.Stop();
                card?.Dispose();
                _checking = null;
                Locked = false;
                _busy(false);
                if (!main.IsClosed)
                {
                    Relist();
                    ShowGone(went);
                }
            }
        }

        /// <summary>The scans that can be asked for a large folder.  A small one is listed again in no time, one with a million files
        /// takes minutes; Windows' record of changes brings the scan of a whole drive up to date in seconds.  So the folders are
        /// listed for a moment, and what is left then comes from the scans.</summary>
        internal sealed class QuickLook
        {
#if TESTS
            internal static int ListFor = 1000, Used;   // ms
#else
            const int ListFor = 1000;   // ms
#endif
            readonly List<(string Path, FileTree Tree, ScanOptions Options)> _scans;
            readonly FileTree[] _now;
            readonly bool[] _asked;
            readonly Func<IPickedItem, ScanProgress, CancellationToken, IPickedItem> _list;
            readonly Func<IPickedItem, FileTree, int, IPickedItem> _from;
            readonly System.Diagnostics.Stopwatch _listing = new System.Diagnostics.Stopwatch();

            internal QuickLook(List<(string Path, FileTree Tree, ScanOptions Options)> scans, Func<IPickedItem, ScanProgress, CancellationToken, IPickedItem> list,
                Func<IPickedItem, FileTree, int, IPickedItem> from)
            {
                (_scans, _list, _from) = (scans, list, from);
                _now = new FileTree[scans.Count];
                _asked = new bool[scans.Count];
            }

            internal IPickedItem Look(IPickedItem item, ScanProgress progress, CancellationToken stop)
            {
                bool Holds(int scan) => (!_asked[scan] || _now[scan] != null) && ScanSet.Contains(_scans[scan].Path, item.Path);
                if (!Enumerable.Range(0, _now.Length).Any(Holds)) return _list(item, progress, stop);
                int left = ListFor - (int)_listing.ElapsedMilliseconds;
                if (left > 0)
                {
                    using var enough = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    long files = Interlocked.Read(ref progress.Files);
                    enough.CancelAfter(left);
                    _listing.Start();
                    try { return _list(item, progress, enough.Token); }
                    catch (OperationCanceledException) when (!stop.IsCancellationRequested) { Interlocked.Exchange(ref progress.Files, files); }
                    finally { _listing.Stop(); }
                }
                for (int i = 0; i < _now.Length; i++)
                {
                    if (!Holds(i) || Now(i, progress, stop) is not FileTree tree) continue;
                    int node = tree.FindByPath(item.Path);
                    if (node < 0 || !tree.IsAlive(node) || !tree.IsDir(node) || tree.Has(node, NodeFlags.Junction)) break;
                    try
                    {
                        if (_from(item, tree, node) is not IPickedItem now) break;
#if TESTS
                        Used++;
#endif
                        return now;
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Win32Exception) { break; }
                }
                return _list(item, progress, stop);   // (gone, or not what a scan takes it for)
            }

            /// <summary>A scan as its drive is now; null where Windows' record does not say what changed.</summary>
            FileTree Now(int scan, ScanProgress progress, CancellationToken stop)
            {
                if (_asked[scan]) return _now[scan];
                try { _now[scan] = ScanEngine.Refresh(_scans[scan].Tree, _scans[scan].Options, progress, stop, out _); }
                catch (Exception ex) when (ex is ScanException || ex is IOException || ex is UnauthorizedAccessException || ex is Win32Exception) { }
                _asked[scan] = true;
                return _now[scan];
            }
        }

        // Files on several threads, folders one after another: each of these is read by all of them.
        (bool Gone, IPickedItem[] Old, IPickedItem[] Now) LookAtAll(PickedItems items, ScanProgress progress, CancellationToken stop, Action counted, Action<string> at,
            QuickLook quick = null)
        {
            var now = new IPickedItem[items.Count];
            _readFiles?.Invoke(items, now, stop);
            void Look(int i)
            {
                WorkPause.Point(stop);
                stop.ThrowIfCancellationRequested();
                var item = items[i];
                try { now[i] ??= quick != null && items.IsFolder(i) ? quick.Look(item, progress, stop) : _look(item, progress, stop); }
                catch (Exception ex) when (IsGone(ex)) { now[i] = ((IListedItem)item).AsGone(); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Win32Exception || ex is ArgumentException ||
                    ex is NotSupportedException || ex is ScanException) { }   // (it stays as it is listed: the run says why it cannot be taken)
                if (!_takeAll && Same(item, now[i])) now[i] = null;
            }
            // A slow file need not stall the next group. Keep one parallel
            // pass for the files, then count folders one at a time as before.
            var options = new ParallelOptions { CancellationToken = stop, MaxDegreeOfParallelism = _takeAll && items.Count >= Many ? 6 : 8 };
            Parallel.For(0, items.Count, options, i =>
            {
                if (items.IsFolder(i)) return;
                Look(i);
                counted?.Invoke();
            });
            for (int i = 0; i < items.Count; i++)
            {
                if (!items.IsFolder(i)) continue;
                at(items.Name(i));
                Look(i);
                counted?.Invoke();
            }
            at(null);
            var differ = Enumerable.Range(0, now.Length).Where(i => now[i] != null).ToArray();
            var old = Array.ConvertAll(differ, i => items[i]);
            var fresh = Array.ConvertAll(differ, i => now[i]);
            return (fresh.Where((item, k) => Gone(item) && !Gone(old[k])).Any(), old, fresh);
        }

        internal static bool IsGone(Exception ex) => ex is FileNotFoundException || ex is DirectoryNotFoundException || ex is Win32Exception { NativeErrorCode: 2 or 3 };

        static bool Gone(IPickedItem item) => item is IListedItem { Gone: true };

        static bool Same(IPickedItem a, IPickedItem b) => b == null ||
            Gone(a) == Gone(b) && a.IsFolder == b.IsFolder && a.Bytes == b.Bytes && a.FileCount == b.FileCount && a.Modified == b.Modified;

        // Keep a selection through a sort or a fresh reading of the same list.
        // The old rows still refer to the snapshot from before _put.
        internal void Relist(bool sorted = false)
        {
            var before = _items;
            int count = Files.PickedCount;
            bool all = count > 0 && count == _shown.Length;
            var picked = count != 0 && !all ? Files.PickedFrom(_shown) : null;
            string keys = sorted ? null : KeysPath;
            _restoring = true;
            try
            {
                Refresh();
                if (all) Files.Pick(0, _shown.Length - 1);
                else if (picked != null)
                {
                    var places = Enumerable.Range(0, _shown.Length);
                    // Replacing a file normally keeps its number. If it moved,
                    // compare paths with the queue's own rules (Delete is exact).
                    if (before.Count == _items.Count && (sorted || Array.TrueForAll(picked, i => before.Path(i) == _items.Path(i))))
                    {
                        var selected = new System.Collections.BitArray(_items.Count);
                        foreach (int i in picked) selected[i] = true;
                        Files.Pick(places.Where(p => selected[_shown[p]]));
                    }
                    else
                    {
                        var paths = new HashSet<string>(picked.Select(before.Path), _paths);
                        Files.Pick(places.Where(p => paths.Contains(_items.Path(_shown[p]))));
                    }
                }
            }
            finally { _restoring = false; }
            Tell();
            if (keys != null) KeysTo(keys, scroll: false);
        }

        // ------------------------------------------------------------------ what SpaceTide itself changed

        readonly HashSet<string> _touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTime _touchedSince;
        CancellationTokenSource _takingIn;

        void Touched(IReadOnlyCollection<string> paths, DateTime since)
        {
            if (Total == 0 && !_locked) return;
            if (_touched.Count == 0) _touchedSince = since;
            _touched.UnionWith(paths);
            if (IsVisible) TakeIn();
        }

        /// <summary>Listed items that SpaceTide itself changed - copied into, moved, renamed, deleted - get their numbers of now, or
        /// are marked as gone: without a word, once the list is on screen and nothing works on it.</summary>
        async void TakeIn()
        {
            if (Total == 0 && !_locked) _touched.Clear();   // (what is listed from now on is looked at then)
            if (_takingIn != null || _touched.Count == 0) return;
            using var stop = _takingIn = new CancellationTokenSource();
            try
            {
                while (_touched.Count > 0 && Total > 0 && !_locked && _outcome == null && !_closed && _canAdd())
                {
                    var (items, since) = (_items, _touchedSince);
                    var touched = new HashSet<string>(_touched, StringComparer.OrdinalIgnoreCase);
                    _touched.Clear();
                    var concerned = await Task.Run(() =>
                    {
                        // those that are, hold or are inside something that was changed
                        var above = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string path in touched)
                            for (string folder = FileTree.FolderOf(path); folder.Length > 2 && above.Add(folder);) folder = FileTree.FolderOf(folder);
                        return Enumerable.Range(0, items.Count).Where(i => !items.Gone(i)).Select(i => items[i])
                            .Where(item => touched.Contains(item.Path) || item.IsFolder && above.Contains(item.Path) || ToolList.Inside(item.Path, touched)).ToArray();
                    });
                    if (concerned.Length == 0) continue;
                    // (a scan that has it already spares the disk)
                    IPickedItem Known(IPickedItem item) => _known != null && item.IsFolder && ToolFileSource.FindIndexed(item.Path, null, out _)?.ScannedAt >= since ? _known(item) : null;
                    var known = concerned.Length > 500 ? new IPickedItem[concerned.Length] : Array.ConvertAll(concerned, Known);
                    var read = concerned.Where((item, k) => known[k] == null).ToArray();
                    var (old, fresh) = (Array.Empty<IPickedItem>(), Array.Empty<IPickedItem>());
                    try { (_, old, fresh) = await Task.Run(() => LookAtAll(new PickedItems(read), new ScanProgress(), stop.Token, null, path => { })); }
                    catch (OperationCanceledException) { }
                    if (stop.IsCancellationRequested || _locked || _outcome != null || _closed || items != _items)
                    {
                        _touched.UnionWith(touched);   // (the list is another one by now)
                        if (stop.IsCancellationRequested) break;
                        continue;
                    }
                    old = old.Concat(concerned.Where((item, k) => known[k] != null)).ToArray();
                    fresh = fresh.Concat(known.Where(item => item != null)).ToArray();
                    if (old.Length == 0) continue;
                    _put(old, fresh);
                    Relist();
                }
            }
            finally { _takingIn = null; }
            if (stop.IsCancellationRequested) TakeIn();
        }

        // ------------------------------------------------------------------ folders listed before they are counted

        CancellationTokenSource _counting;
        readonly HashSet<string> _uncounted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // (those that cannot be read: not tried again by itself)
        bool _closed;

        /// <summary>Folders are being counted: their sizes are not known yet, but will be.</summary>
        internal bool Counting => _counting != null;

        /// <summary>A scan came that may know the folders not counted yet: those at work begin anew.</summary>
        void CountAnew()
        {
            _uncounted.Clear();
            _counting?.Cancel();
        }

        // A folder that no scan holds is listed at once and counted meanwhile: its size, its files and what follows from them
        // appear as they are known.  The list can be used all the time; what works on it ends the counting (Locked).
        async void CountFolders()
        {
            if (_known == null || _counting != null || !Waits(out var waiting)) return;
            bool again;
            using (var stop = _counting = new CancellationTokenSource())
            using (Loading.Begin(_host, Words.Get("Counting…"), report: false, delayBar: true))
            {
                do
                {
                    var known = waiting.Select(_known).ToArray();
                    var counted = Array.TrueForAll(known, item => item == null) ? await Task.Run(() => Count(waiting, stop.Token))
                        : waiting.Select((item, k) => (item, known[k])).Where(pair => pair.Item2 != null).ToList();
                    if (stop.IsCancellationRequested || _locked || _outcome != null || _closed) break;
                    foreach (var (item, now) in counted)
                        if (now == null) _uncounted.Add(item.Path);
                    // (what was taken off the list meanwhile stays off)
                    var listed = new HashSet<IPickedItem>(_unknown.Select(i => _items[i]));
                    counted.RemoveAll(pair => pair.Item2 == null || !listed.Contains(pair.Item1));
                    if (counted.Count == 0) continue;
                    _put(counted.Select(pair => pair.Item1).ToArray(), counted.Select(pair => pair.Item2).ToArray());
                    Relist();
                }
                while (Waits(out waiting));
                again = stop.IsCancellationRequested;
                _counting = null;
            }
            if (again) CountFolders();
            else if (!_closed) Changed?.Invoke();   // (what could not be counted is told in another way than what will be)
        }

        bool Waits(out IPickedItem[] waiting)
        {
            waiting = _locked || _outcome != null || _closed ? null : _unknown.Select(i => _items[i]).Where(item => !_uncounted.Contains(item.Path)).ToArray();
            return waiting?.Length > 0;
        }

        /// <summary>Counts one after another - each is read on all cores - and gives back what is known after a moment, for the list to show it.</summary>
        List<(IPickedItem, IPickedItem)> Count(IPickedItem[] items, CancellationToken stop)
        {
            var counted = new List<(IPickedItem, IPickedItem)>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var item in items)
            {
                IPickedItem now = null;
                try { now = _look(item, new ScanProgress(), stop); }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) when (IsGone(ex)) { now = ((IListedItem)item).AsGone(); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Win32Exception || ex is ArgumentException ||
                    ex is NotSupportedException || ex is ScanException) { }
                counted.Add((item, now));
                if (watch.ElapsedMilliseconds > 400) break;
            }
            return counted;
        }

        /// <summary>All that are marked, said when one more went; once none is, the note goes.</summary>
        internal void ShowGone(bool more)
        {
            var gone = Enumerable.Range(0, _items.Count).Where(_items.Gone).ToList();
            if (gone.Count == 0) Missing.Visibility = Visibility.Collapsed;
            if (gone.Count == 0 || !more) return;
            string title = ToolList.Gone(gone.Count);
            (Window.GetWindow(this) as MainWindow)?.Toast(Words.Get("Checked again.") + " " + title + ".", kind: NoteKind.Done);
            Missing.Show(title, gone.Take(100).Select(i => (_items.Path(i), _items.IsFolder(i), Words.Get("This item was moved, renamed or deleted after it was listed."))).ToList(), gone.Count,
                Words.Get("Remove from list"), () =>
                {
                    Missing.Visibility = Visibility.Collapsed;
                    if (_locked) return;
                    _remove(Enumerable.Range(0, _items.Count).Where(_items.Gone).Select(i => _items[i]).ToArray());
                    Refresh();
                }, gone: true);
        }
    }
}
