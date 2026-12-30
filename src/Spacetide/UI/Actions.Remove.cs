using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // Removing items of the scan, from whatever page lists them: what of them may go, one question, the run, and what to say of it.
    public static partial class Actions
    {
        /// <summary>From this many files on Windows takes its time to put them into the Recycle Bin: the quick way is offered too.</summary>
        const int ManyFiles = 20_000;

        /// <summary>
        /// What of the items picked may be removed, in the order they were picked.  Not what is protected
        /// (<paramref name="blocked"/> of them; the first reason is kept, to be shown when nothing is left), and not
        /// what lies inside a folder that goes too: it goes with the folder, and counted again it would be taken off
        /// the totals a second time.
        /// </summary>
        internal static List<int> Removable(FileTree t, IList<int> nodes, out string firstReason, out int blocked)
        {
            firstReason = null;
            var ok = new HashSet<int>();
            blocked = 0;
            var seen = new HashSet<int>();
            foreach (int n in nodes)
            {
                if (!seen.Add(n)) continue;
                if (Safety.CanDelete(t, n, out string reason)) ok.Add(n);
                else { blocked++; firstReason ??= reason; }
            }
            var allowed = new List<int>();
            foreach (int n in nodes)
            {
                if (!ok.Contains(n) || !seen.Remove(n)) continue;
                bool inside = false;
                for (int a = t.Parent[n]; a >= 0 && !inside; a = a == t.Root ? -1 : t.Parent[a]) inside = ok.Contains(a);
                if (!inside) allowed.Add(n);
            }
            return allowed;
        }

        /// <summary>Moves scanned items to the Recycle Bin after a safety filter and a question (none with
        /// <paramref name="ask"/> false: the page asked one of its own).</summary>
        public static void Recycle(Window owner, FileTree tree, IList<int> nodes, Action after = null, bool ask = true) => Remove(owner, tree, nodes, after, false, ask);

        /// <summary>Deletes scanned items for good - not into the Recycle Bin - after the same safety filter and a
        /// question that says so, with its progress on screen and a way to stop.</summary>
        public static void DeletePermanently(Window owner, FileTree tree, IList<int> nodes, Action after = null, bool ask = true) => Remove(owner, tree, nodes, after, true, ask);

        /// <summary>What is about to go: items of the scan, looked at once more on the drive.</summary>
        sealed class Going
        {
            internal FileTree Tree;
            internal List<int> Nodes;
            internal string[] Paths;
            internal ScannedDelete.Stamp[] Stamps;
            internal int Folders;
            internal long Files, Bytes;
            internal int Workers;
            /// <summary>The drive most of it is on, as it is now.</summary>
            internal VolumeInfo Drive;
            /// <summary>What to mind, for the question.</summary>
            internal readonly List<string> Notes = new List<string>();

            internal string Words => ToolList.Items(Nodes.Count, Folders);
        }

        /// <summary>What became of it.</summary>
        sealed class Gone
        {
            internal bool[] Items;
            internal bool Stopped;
            internal long Files, Bytes;
            internal TimeSpan Took;
            /// <summary>What stayed, "path: reason"; and which of them Windows cannot move to the Recycle Bin.</summary>
            internal readonly List<string> Problems = new List<string>();
            internal readonly List<int> NoBin = new List<int>();
            internal string WhyNoBin;   // the last one's reason
            internal FileHistory History;
        }

        static async void Remove(Window owner, FileTree shown, IList<int> nodes, Action after, bool permanent, bool ask) =>
            await RemoveNow(owner, shown, nodes, after, permanent, ask);

        static async Task RemoveNow(Window owner, FileTree shown, IList<int> nodes, Action after, bool permanent, bool ask)
        {
            var t = shown?.Source;   // Explore's filtered view: the files are the scan's
            var main = owner as MainWindow ?? Application.Current.MainWindow as MainWindow;
            if (t == null || t != S.Tree) { main?.Toast(Words.Get("The scan changed. Select the items again.")); return; }
            if (nodes.Count == 0) return;
            int version = t.Version;
            bool Changed()
            {
                if (S.Tree == t && t.Version == version) return false;
                main?.Toast(Words.Get("The scan changed. Select the items again."));
                return true;
            }
            string page = main?.CurrentPage;
            var way = new DeleteChoice(permanent ? FileErasure.Method.Delete : FileErasure.Method.Recycle);
            var allowed = Removable(t, nodes, out string firstReason, out int blocked);
            if (allowed.Count == 0)
            {
                Dialogs.Info(owner, Words.Get("Protected item"), firstReason != null ? SafetyReasons.Say(firstReason, Words.Get) : Words.Get("Nothing can be removed."));
                return;
            }

#if TESTS
            if (Film != null) { RemoveInFilm(owner, main, t, shown, allowed, after, permanent); return; }
#endif
            // What is on the drive now decides, not what the scan found.  The question comes with the click, whatever else
            // is at work; only the removal itself waits for its turn.
            var look = await Look(main, page, t, allowed);
            if (look == null || Changed()) return;
            var (going, missing, others) = look.Value;
            if (missing.Count > 0)
            {
                string said = missing.Count == 1 ? string.Format(Words.Get("{0} no longer exists."), t.GetName(missing[0]))
                    : string.Format(Words.Get("{0} no longer exist."), ToolList.Items(missing.Count, missing.Count(t.IsDir)));
                t.RemoveMany(missing);
                version = t.Version;
                S.NotifyDataChanged();
                after?.Invoke();
                if (going.Nodes.Count == 0 && others.Count == 0) { main?.Toast(said); return; }
                going.Notes.Add(said);
            }
            if (going.Nodes.Count == 0)
            {
                Dialogs.Problems(owner, Words.Get(permanent ? "Nothing was deleted" : "Nothing was moved"), null, others);
                main?.RefreshAfterFileChanges(allowed.Select(t.GetPath));
                return;
            }
            if (blocked > 0) going.Notes.Add(string.Format(Words.Get("Protected items skipped: {0}."), blocked.ToString("N0")));
            if (others.Count > 0) going.Notes.Add(string.Format(Words.Get(others.Count == 1 ? "{0} item was left out" : "{0} items were left out"), others.Count.ToString("N0")) + ". " + others[0]);
            if (ask && (main != null && !await main.AnswerOn(page) || !Asked(owner, going, shown, way))) return;
            permanent = !way.Recycles;
            if (way.Overwrites) { await Overwrite(); return; }

            // (that reads each folder once more itself, and writes over what it found there)
            async Task Overwrite()
            {
                await main.GetView<DeleteFilesView>("delete").Remove(page, going.Paths, way, (going.Files, going.Bytes));
                after?.Invoke();
            }

            string[] paths = going.Paths;
            bool frees = permanent;
            using var turn = main?.ScheduleWork(page, Words.Get(permanent ? "Delete permanently" : "Move to Recycle Bin") + ": " + (paths.Length == 1 ? t.GetName(going.Nodes[0]) : going.Words), operation: "remove", resource: MainWindow.WorkResource.FileChanges, places: () =>
            {
                var places = new WorkPlaces(frees);
                foreach (string path in paths) places.Writes(path);
                return places;
            });
            if (turn == null)
            {
                if (Changed()) return;
            }
            else
            {
                if (!await turn.Ready) return;
                if (turn.Waited || S.Tree != t || t.Version != version)
                {
                    // what went ahead of it may have changed the items, and the scan may be a newer one: also by the time the question is answered
                    var before = going;
                    going = await Again(main, page, before);
                    if (going == null) return;
                    if (await Task.Run(() => More(going, before)) && (!await main.AnswerOn(page) || !Asked(owner, going, going.Tree, way))) return;
                    permanent = !way.Recycles;
                    if (way.Overwrites) { turn.Dispose(); await Overwrite(); return; }
                    t = going.Tree;
                }
            }

            var gone = permanent ? await DeleteAll(main, page, going) : await RecycleAll(owner, main, page, going);
            var went = new List<int>(going.Nodes.Count);
            long freed = 0;
            for (int i = 0; i < going.Nodes.Count; i++)
            {
                if (!gone.Items[i]) continue;
                freed += t.Alloc[going.Nodes[i]];
                went.Add(going.Nodes[i]);
                if (permanent) RemovedHere.Note(going.Paths[i], false);
            }
            t.RemoveMany(went);
            S.NotifyDataChanged();
            await S.TakeOff(going.Paths.Where((path, i) => gone.Items[i]).ToList());   // (and off the other scans, and the lists)
            after?.Invoke();
            turn?.Dispose();   // (what waits behind it goes on while the result is read)

            bool all = went.Count == going.Nodes.Count;
            string done = permanent
                ? gone.Files == 0 && !all ? null : string.Format(Words.Get(gone.Files == 1 ? "Deleted {0} file ({1}) in {2}" : "Deleted {0} files ({1}) in {2}"), gone.Files.ToString("N0"), Format.Bytes(gone.Bytes), Format.Duration(gone.Took))
                : went.Count == 0 ? null : string.Format(Words.Get("Moved {0} to the Recycle Bin, {1}"), ToolList.Items(went.Count, went.Count(t.IsDir)), Format.Bytes(freed));
            void BinChanged()
            {
                if (!permanent && went.Count > 0)
                    main?.RefreshAfterFileChanges(MainWindow.ChangedBins(going.Paths.Where((path, i) => gone.Items[i])));
            }
            if (gone.NoBin.Count == 0) BinChanged();   // (else after the question below, whose answer is for this scan)
            // a folder that went only in part has other sizes now
            if (permanent && !all && gone.Files > 0)
            {
                var partial = going.Paths.Where((path, i) => !gone.Items[i]).ToArray();
                main?.RefreshAfterFileChanges(partial, partial);
            }
            if (gone.Stopped) done = done == null ? Words.Get(permanent ? "Stopped. Nothing was deleted." : "Stopped. Nothing was moved.") : Words.Get("Stopped.") + " " + done;
            string log = gone.History.LogFile;
            if (went.Count > 0 || gone.Files > 0) main?.PassUndo();
            if (done != null && !permanent && went.Count > 0 && log != null && main != null)
                main.Toast(done, Words.Get("Undo"), () => _ = UndoRuns.Recycled(main, page, log, gone.History.Began, done, ask: false));
            else if (done != null) main?.Toast(done, kind: NoteKind.Done);
            if (gone.Problems.Count > 0)
                Dialogs.Problems(owner, Words.Get(permanent ? went.Count == 0 && gone.Files == 0 ? "Nothing was deleted" : "Not everything was removed" : went.Count == 0 ? "Nothing was moved" : "Some items were not moved"), null, gone.Problems);
            if (gone.NoBin.Count == 0) return;
            if (main != null && !await main.AnswerOn(page))
            {
                BinChanged();
                return;
            }
            int folders = gone.NoBin.Count(t.IsDir);
            string left = ToolList.Items(gone.NoBin.Count, folders);
            if (Dialogs.Confirm(owner, string.Format(Words.Get("Delete {0} permanently?"), left), Words.Get(gone.NoBin.Count == 1 ? gone.WhyNoBin
                    : "Windows can't move these items to the Recycle Bin. They may be too large for it or have very long paths, or the drive has none. You can delete them permanently instead.") + " " + Words.Get("Permanent deletion cannot be undone."), string.Format(Words.Get("Delete {0} permanently"), left), danger: true, review: true, items: Listed(t, gone.NoBin)))
                await RemoveNow(owner, t, gone.NoBin, after, permanent: true, ask: false);
            BinChanged();
        }

        /// <summary>The same items as the scan on screen and the drive have them now; null when it was stopped or none is left, which is said.</summary>
        static async Task<Going> Again(MainWindow main, string page, Going before)
        {
            var now = S.Tree;
            var nodes = now == null ? new List<int>() : before.Paths.Select(now.FindByPath).Where(node => node >= 0).ToList();
            var look = nodes.Count == 0 ? null : await Look(main, page, now, nodes);
            if (nodes.Count > 0 && look == null) return null;
            if (look?.Going.Nodes.Count > 0) return look.Value.Going;
            main.Toast(look?.Others.Count > 0 ? look.Value.Others[0] : string.Format(Words.Get(before.Paths.Length == 1 ? "{0} no longer exists." : "{0} no longer exist."), before.Paths.Length == 1 ? FilePanel.NameOf(before.Paths[0]) : before.Words), kind: NoteKind.Problem);
            return null;
        }

        static bool More(Going now, Going before)
        {
            if (now.Files > before.Files || now.Bytes > before.Bytes) return true;
            if (now.Tree == before.Tree) return false;
            var was = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < before.Paths.Length; i++) was[before.Paths[i]] = before.Nodes[i];
            return now.Nodes.Where((node, i) => FileErasure.HoldsMore(now.Tree, node, before.Tree, was[now.Paths[i]])).Any();
        }

        /// <summary>Compares the items with what is on the drive: those that can go, those that are gone already and, as "path: reason",
        /// those that are not what the scan saw.  Null when it was stopped.</summary>
        static async Task<(Going Going, List<int> Missing, List<string> Others)?> Look(MainWindow main, string page, FileTree t, List<int> nodes)
        {
            var paths = nodes.Select(t.GetPath).ToArray();
            var stamps = new ScannedDelete.Stamp[paths.Length];
            var why = new string[paths.Length];   // ("": it is gone)
            int workers = 1;
            VolumeInfo drive = null;
            using (var stop = new CancellationTokenSource())
            using (main?.ShowBusy(page, Words.Get("Checking selected items…"), stop.Cancel, minimize: false, prepares: true))
            {
                var token = stop.Token;
                var checking = Task.Run(() =>
                {
                    workers = FastDelete.DefaultThreads(paths[0]);
                    Parallel.For(0, paths.Length, new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = token }, i =>
                    {
                        try { stamps[i] = ScannedDelete.Review(t, nodes[i], paths[i]); }
                        catch (Win32Exception ex) when (ex.NativeErrorCode is 2 or 3 && DriveThere(paths[i])) { why[i] = ""; }
                        catch (Exception ex) { why[i] = ex.Message; }
                    });
                    var most = nodes.Select((node, i) => (Path: paths[i], Bytes: t.Alloc[node])).GroupBy(item => char.ToUpperInvariant(item.Path[0])).OrderByDescending(on => on.Sum(item => item.Bytes)).First();
                    drive = VolumeInfo.ForPath(most.First().Path);
                });
                // a drive that does not answer holds its worker, not the person who pressed Stop: nothing was changed yet
                await Task.WhenAny(checking, Task.Delay(Timeout.Infinite, token));
                if (token.IsCancellationRequested)
                {
                    _ = checking.ContinueWith(left => left.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    return null;
                }
                await checking;
            }
            var ready = Enumerable.Range(0, paths.Length).Where(i => why[i] == null).ToArray();
            var going = new Going
            {
                Tree = t, Nodes = ready.Select(i => nodes[i]).ToList(), Paths = ready.Select(i => paths[i]).ToArray(), Stamps = ready.Select(i => stamps[i]).ToArray(), Workers = workers, Drive = drive,
            };
            foreach (int node in going.Nodes)
            {
                bool folder = t.IsDir(node);
                if (folder) going.Folders++;
                going.Files += folder ? t.Files[node] : 1;
                going.Bytes += t.Alloc[node];
            }
            return (going, nodes.Where((node, i) => why[i] == "").ToList(), paths.Select((path, i) => string.IsNullOrEmpty(why[i]) ? null : path + ": " + CopyStatus.Reason(why[i])).Where(said => said != null).ToList());
        }

        static ReviewTable.Items Listed(FileTree t, List<int> nodes) =>
            new ReviewTable.Items(nodes.Count, i => new ReviewTable.Row(t.GetPath(nodes[i]), t.IsDir(nodes[i]), null, bytes: t.Alloc[nodes[i]], modified: t.Modified[nodes[i]]), null, detailIsSize: true)
            {
                Largest = nodes.Max(node => t.Alloc[node]), OnDisk = true,
            };

        /// <summary>The question, as the Delete page asks it, with the choice how they go in it.</summary>
        static bool Asked(Window owner, Going going, FileTree shown, DeleteChoice way)
        {
            var t = going.Tree;
            string Titled(string text) => string.Format(Words.Get(text), going.Words);
            long hidden = shown == t ? 0 : going.Nodes.Sum(node => t.IsDir(node) ? (long)t.Files[node] - shown.Files[node] : 0);
            if (hidden > 0) going.Notes.Insert(0, string.Format(Words.Get("This includes {0} your filters hide."), ToolList.Count(hidden, "file", "files")));
            if (going.Nodes.Select(S.Apps.Containing).FirstOrDefault(found => found != null) is { } app)
                going.Notes.Insert(0, string.Format(Words.Get(going.Nodes.Count == 1 ? "This belongs to the installed app \"{0}\". Use its uninstaller to remove the app." : "Some of these belong to the installed app \"{0}\". Use its uninstaller to remove the app."), app.Name));
            var items = Listed(t, going.Nodes);
            items.Summary = going.Words + (going.Folders > 0 ? ", " + ToolList.Count(going.Files, "file", "files") : "") + ", " + Format.Bytes(going.Bytes);
            string erased = null;
            Dialogs.Asking Says()
            {
                var notes = new List<string>(going.Notes);
                if (way.Recycles && going.Files >= ManyFiles) notes.Add(Words.Get("Windows can take minutes to move this many files. Deleting permanently is quicker, skips the Recycle Bin and cannot be undone."));
                if (!way.Recycles) notes.Add(erased ??= ErasedNote(going.Paths).Trim());
                notes.Add(way.Mind(going.Drive));
                return new Dialogs.Asking
                {
                    Title = Titled(way.Question), Message = way.Means, Ok = Titled(way.Answer), Warning = string.Join("\n", notes.Where(note => !string.IsNullOrEmpty(note))),
                    Aside = way.Overwrites ? way.Writes(going.Bytes) : DriveRoom.After(going.Drive, going.Bytes, bin: way.Recycles),
                };
            }
            return Dialogs.ConfirmDelete(owner, way, items, Says);
        }

        static async Task<Gone> DeleteAll(MainWindow main, string page, Going going)
        {
            var t = going.Tree;
            using var history = History(page == "commander" ? page : "Files");
            var gone = new Gone { Items = new bool[going.Nodes.Count], History = history };
            using var stop = new CancellationTokenSource();
            using var busy = main?.ShowBusy(page, going.Nodes.Count == 1 ? string.Format(Words.Get("Deleting {0}…"), t.GetName(going.Nodes[0])) : string.Format(Words.Get("Deleting {0} items…"), going.Nodes.Count.ToString("N0")),
                stop.Cancel, about: Words.Get("Permanent deletion cannot be undone."));
            var progress = new FastDelete.Progress { Removed = (path, size) => history.Record(FileHistory.Deleted, path, size) };
            var watch = System.Diagnostics.Stopwatch.StartNew();
            using (CopyView.Every(120, () =>
            {
                long now = Interlocked.Read(ref progress.Files), files = Math.Max(1, going.Files);
                double rate = now / Math.Max(0.2, watch.Elapsed.TotalSeconds);
                string left = rate > 0 && now < files ? ", " + string.Format(Words.Get("about {0} left"), Format.Duration(TimeSpan.FromSeconds((files - now) / rate))) : "";
                busy?.Update(null, Math.Min(1, now / (double)files), string.Format(Words.Get("{0} of {1} files ({2}) at {3} files/s"),
                    now.ToString("N0"), files.ToString("N0"), Format.Bytes(Interlocked.Read(ref progress.Bytes)), rate.ToString("N0")) + left);
            }))
                await Task.Run(() => Parallel.For(0, going.Nodes.Count, new ParallelOptions { MaxDegreeOfParallelism = going.Workers }, (i, loop) =>
                {
                    if (stop.IsCancellationRequested) { loop.Stop(); return; }
                    var item = ScannedDelete.Remove(t, going.Nodes[i], going.Paths[i], going.Stamps[i], progress, stop.Token, going.Nodes.Count == 1 ? going.Workers : 1);
                    gone.Items[i] = item.RootRemoved;
                    if (item.RootRemoved || stop.IsCancellationRequested) return;
                    lock (gone.Problems)
                        if (item.ErrorSamples.Count == 0) gone.Problems.Add(going.Paths[i] + ": " + Words.Get("It may be in use."));
                        else foreach (string error in item.ErrorSamples) gone.Problems.Add(CopyStatus.Reason(error));
                }));
            gone.Stopped = history.Stopped = stop.IsCancellationRequested;
            history.Left = Math.Max(0, going.Files - progress.Files);
            (gone.Files, gone.Bytes, gone.Took) = (progress.Files, progress.Bytes, watch.Elapsed);
            return gone;
        }

        static async Task<Gone> RecycleAll(Window owner, MainWindow main, string page, Going going)
        {
            var t = going.Tree;
            using var history = History(page == "commander" ? page : "Files");
            var gone = new Gone { Items = new bool[going.Nodes.Count], History = history };
            using var stop = new CancellationTokenSource();
            using var busy = main?.ShowBusy(page, Words.Get("Moving to the Recycle Bin…"), stop.Cancel, about: Words.Get("You can restore these items until the Recycle Bin is emptied."));
            IntPtr window = owner != null ? new WindowInteropHelper(owner).Handle : IntPtr.Zero;
            int went = 0;
            using (CopyView.Every(150, () => busy?.Update(null, going.Nodes.Count == 1 ? -1 : Volatile.Read(ref went) / (double)going.Nodes.Count,
                       going.Nodes.Count == 1 ? "" : string.Format(Words.Get("{0} of {1}"), Volatile.Read(ref went).ToString("N0"), going.Nodes.Count.ToString("N0")))))
                await Task.Run(() =>
                {
                    var index = new Dictionary<string, int>(going.Paths.Length, StringComparer.Ordinal);
                    for (int i = 0; i < going.Paths.Length; i++) index[going.Paths[i]] = i;
                    string error = ShellRecycle.Run(going.Paths, window, (path, recycled) =>
                    {
                        int i = index[path];
                        gone.Items[i] = true;
                        Interlocked.Increment(ref went);
                        history.Record(recycled ? FileHistory.Recycled : FileHistory.Deleted, path, t.Size[going.Nodes[i]]);   // (the files' sizes, as every page has them logged)
                        RemovedHere.Note(path, recycled);
                    }, path =>
                    {
                        int i = index[path];
                        if (!going.Stamps[i].Matches(ScannedDelete.Review(t, going.Nodes[i], path)))
                            throw new IOException(Words.Get("The item changed. Refresh and select it again."));
                        ScannedDelete.CheckRecycleContents(t, going.Nodes[i], path);
                        return true;
                    }, failed: (path, reason) =>
                    {
                        if (ShellRecycle.OnlyForGood(reason)) { gone.NoBin.Add(going.Nodes[index[path]]); gone.WhyNoBin = reason; }
                        else gone.Problems.Add(path + ": " + CopyStatus.Reason(reason));
                    }, stop: stop.Token);
                    if (error != null) gone.Problems.Add(CopyStatus.Reason(error));
                });
            gone.Stopped = history.Stopped = stop.IsCancellationRequested;
            history.Left = going.Nodes.Where((node, i) => !gone.Items[i]).Sum(node => t.IsDir(node) ? (long)t.Files[node] : 1);
            return gone;
        }
    }
}
