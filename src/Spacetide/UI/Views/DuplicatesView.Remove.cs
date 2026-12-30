using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Takes the marked copies away, or puts links in their places.  Each is compared with the one that stays, byte for byte, right before.
    public partial class DuplicatesView
    {
        /// <summary>To the Recycle Bin, or for good: the button offers both, as wherever files are listed.</summary>
        void Remove_Click(object sender, RoutedEventArgs e) =>
            Actions.DeleteMenu(RemoveBtn, Marks.Marked, () => RemoveMarked(permanent: false), () => RemoveMarked(permanent: true));

        async void RemoveMarked(bool permanent) => await Remove(hardLink: false, permanent);

        async void HardLink_Click(object sender, RoutedEventArgs e) => await Remove(hardLink: true);

        /// <summary>The marked copies with the one that stays for each.  A hard link needs one on the same drive: the copies without are listed apart.</summary>
        /// <param name="driveOf">The drive a file is on, where it has been asked for already.</param>
        (List<GoingCopy> Going, List<GoingCopy> Elsewhere) Plan(bool hardLink, Func<string, string> driveOf = null)
        {
            driveOf ??= VolumeInfo.GetVolumeRoot;
            var going = new List<GoingCopy>();
            var elsewhere = new List<GoingCopy>();
            foreach (var group in _groups)
            {
                var stays = CopyMarks.Stays(group);
                if (!group.Files.Any(f => f.Selected && f != stays)) continue;
                var onDrive = hardLink ? group.Files.Where(f => !f.Selected || f == stays)
                    .GroupBy(f => driveOf(f.Path), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(v => v.Key, v => v.First(), StringComparer.OrdinalIgnoreCase) : null;
                foreach (var file in group.Files)
                {
                    if (!file.Selected || file == stays) continue;
                    if (!hardLink) going.Add(new GoingCopy(group, file, stays, Marks.OnDisk(file)));
                    else if (onDrive.TryGetValue(driveOf(file.Path), out var near)) going.Add(new GoingCopy(group, file, near, Marks.OnDisk(file)));
                    else elsewhere.Add(new GoingCopy(group, file, stays, Marks.OnDisk(file)));
                }
            }
            return (going, elsewhere);
        }

        bool _asked;    // a removal is being asked about, waits its turn or is at work: a second click asks nothing
        MainWindow.WorkSlot _waits;

        void SayQueued()
        {
            if (_waits?.Waiting == true) _main.SayWaits(_waits);
        }

        async Task Remove(bool hardLink, bool permanent = false, HashSet<DupFile> only = null)
        {
            if (_cts != null) { _main.Toast(Words.Get("Wait until the list is ready.")); return; }
            if (_asked) { SayQueued(); return; }
            _asked = true;
            try { await RemoveOnce(hardLink, permanent, only); }
            finally { _asked = false; }
        }

        /// <param name="only">Of the marked copies only these: what Windows could not recycle.</param>
        async Task RemoveOnce(bool hardLink, bool permanent, HashSet<DupFile> only)
        {
            var t = _searchTree;
            if (t == null || _cts != null) return;
            var owner = Window.GetWindow(this);
            Func<string, string> driveOf = null;
            if (hardLink)
            {
                // Which drive a folder is on is Windows' to say (one may be mounted in a folder), once for each folder and not in the
                // window's thread: a share that is off, or a hundred thousand sets, would hold it up.
                var folders = _groups.Where(group => group.Files.Any(file => file.Selected)).SelectMany(group => group.Files).Select(file => FileTree.FolderOf(file.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                using (Loading.Begin(this, Words.Get("Checking selected items…"), delayBar: true))
                {
                    var drives = await Task.Run(() => folders.ToDictionary(folder => folder, folder => Wsl.ReadOnly(folder) ? Path.GetPathRoot(folder) : VolumeInfo.GetVolumeRoot(folder), StringComparer.OrdinalIgnoreCase));
                    driveOf = path => drives.TryGetValue(FileTree.FolderOf(path), out string root) ? root : VolumeInfo.GetVolumeRoot(path);
                }
                if (_searchTree != t || _cts != null) return;
            }
            var (plan, elsewhere) = Plan(hardLink, driveOf);
            if (only != null) plan.RemoveAll(copy => !only.Contains(copy.Copy));
            if (plan.Count == 0)
            {
                if (elsewhere.Count > 0) Dialogs.Info(owner, Words.Get("Hard links need a copy on the same drive"),
                    Words.Get("Hard links work only within one drive. In each set, clear the mark of one copy on the drive where you want the links."));
                return;
            }
            foreach (var copy in plan.Concat(elsewhere))
            {
                if (Safety.CanDelete(t, copy.Copy.Node, out string reason)) continue;
                Dialogs.Info(owner, Words.Get("Protected item"), copy.Path + "\n\n" + CopyStatus.Sentence(reason));
                return;
            }
            using (Loading.Begin(this, Words.Get("Checking selected items…"), delayBar: true)) await ReadDrives();
            if (_searchTree != t || _cts != null) return;
            var others = Others.Leave;
            if (!await _main.AnswerOn("dupes") || !(hardLink ? AskLinks(owner, plan, elsewhere, out others) : AskRemove(owner, plan, permanent))) return;
            using var linux = _main.ReadLinux((others == Others.Leave ? plan : plan.Concat(elsewhere)).Select(copy => copy.Keeper.Path));
            if (linux != null && (!await linux.Ready() || _searchTree != t || _cts != null)) return;
            // (each copy is compared with the one that stays when its turn comes, so nothing need be asked again)
            using var turn = _main.ScheduleWork("dupes", hardLink ? Words.Get("Link duplicate copies") : Words.Get("Remove duplicate copies"), operation: "remove-copies", resource: MainWindow.WorkResource.FileChanges, places: () =>
            {
                var places = new WorkPlaces(frees: permanent || hardLink);
                foreach (var copy in others == Others.Leave ? plan : plan.Concat(elsewhere))
                {
                    places.Writes(copy.Copy.Path);
                    places.Reads(copy.Keeper.Path);
                }
                return places;
            }, shows: true);
            _waits = turn;
            if (!await turn.Ready || _searchTree != t || _cts != null) return;
            var run = new DoneRun { Going = plan, Permanent = permanent, Links = hardLink };
            if (others != Others.Leave) run.Going = plan.Concat(elsewhere).ToList();
            var linked = new HashSet<GoingCopy>(hardLink ? plan : Enumerable.Empty<GoingCopy>());
            DuplicateFinder.CopyAction? ActionOf(GoingCopy copy) => linked.Contains(copy) ? DuplicateFinder.CopyAction.HardLink
                : hardLink && others == Others.Link ? DuplicateFinder.CopyAction.SymbolicLink : permanent ? DuplicateFinder.CopyAction.Delete : (DuplicateFinder.CopyAction?)null;
            await Carry(run, ActionOf, t, owner);
            NoteGone(run, t);
            ShowDone(run);
        }

        /// <param name="actionOf">What is done with a copy; none, it goes to the Recycle Bin.</param>
        async Task Carry(DoneRun run, Func<GoingCopy, DuplicateFinder.CopyAction?> actionOf, FileTree t, Window owner)
        {
            using var stop = new CancellationTokenSource();
            string doing = Words.Get(run.Links ? "Verifying and linking duplicates…" : "Verifying and removing duplicates…");
            using var busy = _main.ShowBusy("dupes", doing, stop.Cancel, about: Words.Get("Each copy is compared byte for byte with the kept file first."));
            busy.Holds(FindRow, FindTools, ResultHeader, Results, Strip);
            IntPtr hwnd = owner != null ? new WindowInteropHelper(owner).Handle : IntPtr.Zero;
            using var history = Actions.History("Duplicates");
            var clock = Stopwatch.StartNew();
            int went = 0;
            using (CopyView.Every(150, () => busy.Update(doing, Volatile.Read(ref went) / (double)run.Going.Count, string.Format(Words.Get("{0} of {1}"), Volatile.Read(ref went).ToString("N0"), run.Going.Count.ToString("N0")))))
                try { await Task.Run(() =>
                {
                    var verifier = new DuplicateFinder.CopyVerifier();
                    void Act(GoingCopy copy, DuplicateFinder.CopyAction action)
                    {
                        if (!verifier.Act(copy.Keeper.Path, copy.Path, copy.Group.Size, action, t, out string reason, copy.Keeper.Node, copy.Copy.Node, stop.Token))
                            throw new IOException(reason == "content changed since the search" && copy.Copy.Likely ? "the contents differ: only the samples were the same" : reason);
                    }
                    var toBin = new List<GoingCopy>();
                    foreach (var copy in run.Going)
                    {
                        if (actionOf(copy) is not DuplicateFinder.CopyAction action) { toBin.Add(copy); continue; }
                        if (stop.IsCancellationRequested) break;
                        try { Act(copy, action); }
                        catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
                        catch (Exception ex) { copy.Problem = CopyStatus.Sentence(ShellRecycle.Failure(ex)); went++; continue; }
                        bool deleted = action == DuplicateFinder.CopyAction.Delete;
                        copy.Done = Words.Get(deleted ? "Deleted" : action == DuplicateFinder.CopyAction.HardLink ? "Hard link" : "Symbolic link");
                        history.Record(deleted ? FileHistory.Deleted : action == DuplicateFinder.CopyAction.HardLink ? FileHistory.Linked : FileHistory.LinkedTo, copy.Path, copy.Group.Size, copy.Keeper.Path);
                        if (deleted) RemovedHere.Note(copy.Path, false);
                        else run.Linked.Add(copy);
                        went++;
                    }
                    if (toBin.Count > 0 && !stop.IsCancellationRequested) Recycle(toBin);

                    void Recycle(List<GoingCopy> copies)
                    {
                        var byPath = copies.ToDictionary(p => p.Path, StringComparer.Ordinal);
                        string error = ShellRecycle.Run(byPath.Keys.ToArray(), hwnd, (path, recycled) =>
                        {
                            var copy = byPath[path];
                            // (what the bin cannot take is refused before Windows touches it, below; should one go for good all the same, it is said)
                            copy.Recycled = recycled;
                            copy.Done = Words.Get(recycled ? "Recycled" : "Deleted permanently");
                            if (recycled) run.Recycled++;
                            history.Record(recycled ? FileHistory.Recycled : FileHistory.Deleted, path, copy.Group.Size, copy.Keeper.Path);
                            RemovedHere.Note(path, recycled);
                            went++;
                        }, path =>
                        {
                            Act(byPath[path], DuplicateFinder.CopyAction.Verify);
                            return true;
                        }, failed: (path, reason) =>
                        {
                            byPath[path].Problem = CopyStatus.Sentence(reason);
                            if (ShellRecycle.OnlyForGood(reason)) run.NoBin.Add(byPath[path].Copy);
                            went++;
                        }, stop: stop.Token);
                        run.Error = error == null ? null : CopyStatus.Sentence(error);
                    }
                }); }
                // (whatever happens, what went is taken off the sets and said)
                catch (Exception ex) { run.Error = CopyStatus.Sentence(ShellRecycle.Failure(ex)); }
            run.Took = clock.Elapsed;
            run.Stopped = stop.IsCancellationRequested;
            var failed = run.Going.Where(copy => copy.Done == null && copy.Problem != null).ToList();
            if (failed.Count > 0 || run.Error != null) ErrorLog.Add("dupes", run.Error ?? Words.Get("Not everything was removed"), failed.Select(copy => (copy.Path, copy.Problem)));
            foreach (var copy in run.Going)
                if (copy.Done == null) copy.Problem ??= run.Stopped ? Words.Get("Stopped before this copy") : run.Error ?? Words.Get("Windows skipped this item.");
            (run.Log, run.Began) = (history.LogFile, history.Began);
        }

        /// <summary>What went is taken out of the sets, and out of the scan the rest of the app shows.</summary>
        void NoteGone(DoneRun run, FileTree searched)
        {
            var t = AppState.I.Tree;
            List<int> gone = new List<int>(), goneThere = new List<int>();   // (from the scan shown, and from the one that was searched)
            var went = new HashSet<DupFile>();
            foreach (var copy in run.Going)
            {
                if (copy.Done == null) continue;
                var file = copy.Copy;
                went.Add(file);
                // the entry the search found, in the scan it ran on; by path when the scan shown now is another one
                // (it can be refreshed in between)
                Forget(searched, file.Node);
                if (t != null && !ReferenceEquals(t, searched)) Forget(t, t.FindByPath(file.Path));

                void Forget(FileTree tree, int node)
                {
                    if (node < 0 || node >= tree.Count || tree.IsDir(node) || !tree.IsAlive(node)) return;
                    if (run.Linked.Contains(copy))
                    {
                        tree.AdjustFile(node, 0, 0);
                        tree.Modified[node] = copy.Keeper.Modified;   // (one file by two names has one date)
                        tree.Flags[node] |= NodeFlags.LinkDuplicate;
                    }
                    else (ReferenceEquals(tree, t) ? gone : goneThere).Add(node);
                }
            }
            t?.RemoveMany(gone);     // files only, so none inside another
            if (goneThere.Count > 0) searched.RemoveMany(goneThere);
            _ = AppState.I.TakeOff(run.Going.Where(copy => copy.Done != null && !run.Linked.Contains(copy)).Select(copy => copy.Copy.Path).ToList());
            if (run.Recycled > 0) _main.RefreshAfterFileChanges(MainWindow.ChangedBins(went.Select(file => file.Path)));
            BeforeChangingSets();
            foreach (var group in run.Going.Where(c => c.Done != null).Select(c => c.Group).Distinct().ToList())
            {
                group.Files.RemoveAll(went.Contains);
                if (!group.Files.Any(f => f.Selected)) group.Kept = KeepRule.None;
            }
            _groups.RemoveAll(group => group.Files.Count < 2);
            Marks = new CopyMarks(_searchTree, _groups);
            ForgetFolders();
            AppState.I.NotifyDataChanged();
        }
    }
}
