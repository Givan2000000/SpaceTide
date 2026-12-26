using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.UI.Controls;
using FilePreview = Spacetide.Core.Cleanup.CleanupRunner.FilePreview;

namespace Spacetide.UI.Views
{
    // What a row's own action does, and the clean-up of all that is marked: checked, asked about once with everything listed,
    // done in one run, and told with what each item freed.
    internal partial class CleanupView
    {
        const string BinChanged = "More was put in the Recycle Bin while the other items were cleaned, so it was left as it is. Empty it again to see what it holds now.";

        /// <summary>What goes in a run: a row, and for a build folder how it was when it was asked about.</summary>
        sealed class Job
        {
            internal CleanRow Row;
            /// <summary>The folders chosen in it when it was asked about: the marks can change while the run waits its turn.  None: all of it.</summary>
            internal FilePreview.FolderSelection Part;
            internal ScannedDelete.Stamp Reviewed;
            internal bool Bin => Row.Item?.Action == CleanupAction.EmptyRecycleBin;
            internal long Bytes, Files;
            // what came of it
            internal bool Done, Stopped, RootRemoved;
            internal long Before, Freed;   // (Before: what the run had freed when it came to this one)
            internal int Failed;
            internal string Why;
        }

        async void Act(CleanRow row)
        {
            if (row == null || row.Act == null || !row.CanAct) return;
            var it = row.Item;
            if (it == null) { await Run(new[] { row }); return; }
            if (it.Command.Length > 0)
            {
                if (Actions.CopyText(it.Command, _main)) _main.Toast(string.Format(Words.Get("Copied: {0}. Run it in a terminal to free the space."), it.Command), kind: NoteKind.Done);
                return;
            }
            switch (it.Action)
            {
                case CleanupAction.CleanFolders when it.PreviewTempFiles:
                    Choose(row);
                    Folders.Show(row, row.NeedsRights, alone: !Panes.SideShown);
                    ShowSide();
                    return;
                case CleanupAction.CleanFolders when row.NeedsRights:
                    if (Dialogs.Confirm(_main, Words.Get("Administrator rights needed"), string.Format(Words.Get("Cleaning \"{0}\" needs administrator rights. Restart SpaceTide as administrator?"), row.Name), Words.Get("Restart as administrator")))
                        _main.RestartAsAdmin();
                    return;
                case CleanupAction.CleanFolders:
                    await Run(new[] { row });
                    return;
                case CleanupAction.EmptyRecycleBin:
                    await EmptyBin(row);
                    return;
                case CleanupAction.RunCommand:
                    if (it.CommandElevated && !Dialogs.Confirm(_main, row.Name, Words.Get(it.Description) + "\n\n" + Words.Get("Windows will ask for administrator permission, and a console window shows the progress."), row.Act.TrimEnd('…')))
                        return;
                    string err = CleanupCatalog.RunCommand(it);
                    if (err == null) _main.Toast(string.Format(Words.Get("Started: {0}. Scan again afterwards to see the result."), row.Name));
                    else if (err != "Canceled.") Dialogs.Error(_main, row.Name, err);
                    return;
                case CleanupAction.Open:
                    CleanupCatalog.Open(it);
                    return;
            }
        }

        async void Clean_Click(object sender, RoutedEventArgs e) => await Run(Everything().Where(row => row.Marked != false).ToList());

        // ---- the Recycle Bin by itself

        async Task EmptyBin(CleanRow row)
        {
            if (_asked) { SayQueued(); return; }
            _asked = true;
            try
            {
                if (await EmptyBin(_main, this, "clean", row.Item, row.Changed, turn => _waits = turn) is not bool emptied) return;
                if (emptied) row.Mark(false);
            }
            finally { _asked = false; }
            _drives.Forget();
            await Remeasure(new[] { row });
        }

        /// <summary>
        /// Counted now, not when the page was measured: the question names what is in the bin as it is asked, and asks again if
        /// more went into the bin while it was open or while other work on files had its turn.  Null: it was not emptied, as was wished.
        /// </summary>
        internal static async Task<bool?> EmptyBin(MainWindow main, FrameworkElement page, string key, CleanupItem bin, Action counted = null, Action<MainWindow.WorkSlot> waits = null)
        {
            MainWindow.WorkSlot turn = null;
            await CountBin(page, bin);
            while (true)
            {
                counted?.Invoke();
                if (!await main.AnswerOn(key)) { turn?.Dispose(); return null; }
                long files = bin.Files, bytes = bin.Bytes;
                if (!Dialogs.Confirm(main, Words.Get("Empty the Recycle Bin?"), ToolList.Say(files, "1 item ({1}) on all drives will be deleted permanently.", "{0} items ({1}) on all drives will be deleted permanently.", Format.Bytes(bytes)), Words.Get("Empty Recycle Bin"), danger: true, review: true))
                { turn?.Dispose(); return null; }
                turn ??= main.ScheduleWork(key, string.Format(Words.Get("Clean {0}"), Words.Get(bin.Title)), operation: "clean-files", resource: MainWindow.WorkResource.FileChanges);
                waits?.Invoke(turn);
                if (!await turn.Ready) return null;
                await CountBin(page, bin);
                if (!BinGrew(bin, files, bytes)) break;
            }
            using var _ = turn;
            using var busy = main.ShowBusy(key, Words.Get("Emptying the Recycle Bin…"), holdsResults: false,
                about: Words.Get("Windows empties the bin in one step, so it cannot be paused or stopped."));
            IntPtr hwnd = new WindowInteropHelper(main).Handle;
            bool emptied = await Task.Run(() => RecycleBins.Empty(hwnd, bin.SilentDrives));
            busy.Dispose();
            if (emptied)
            {
                using var history = Actions.History("Cleanup");
                history.Record(FileHistory.Emptied, "Recycle Bin");
                main.RefreshAfterFileChanges(MainWindow.ChangedBins());
                main.Toast(Words.Get("Recycle Bin emptied"), kind: NoteKind.Done);
            }
            else main.Toast(Words.Get("Could not empty the Recycle Bin"), kind: NoteKind.Problem);
            return emptied;
        }

        static async Task CountBin(FrameworkElement page, CleanupItem bin)
        {
            using (Loading.Begin(page, Words.Get("Checking the Recycle Bin"), delayBar: true))
                await Task.Run(() => CleanupCatalog.Measure(bin, null, CancellationToken.None, Words.Get));
        }

        /// <summary>True when the bin holds more now than the counts it was measured at (the counts the person agreed to).</summary>
        static bool BinGrew(CleanupItem bin, long files, long bytes) => bin.Files > files || bin.Bytes > bytes;

        // ---- everything that is marked, or one row

        bool _asked;    // a run is being asked about, waits its turn or is at work: a second click asks nothing
        MainWindow.WorkSlot _waits;

        void SayQueued()
        {
            if (_waits?.Waiting == true) _main.SayWaits(_waits);
        }

        async Task Run(IList<CleanRow> asked)
        {
            if (asked.Count == 0) return;
            if (_asked) { SayQueued(); return; }
            _asked = true;
            try { await RunOnce(asked); }
            finally { _asked = false; }
        }

        async Task RunOnce(IList<CleanRow> asked)
        {
            bool one = asked.Count == 1;
            var tree = _searched;
            int version = tree?.Version ?? 0;

            var jobs = new List<Job>();
            var kept = new List<string>();
            foreach (var row in asked)
            {
                if (row.Folder != null && (row.Tree != tree || !tree.IsAlive(row.Folder.Node) || _sourceTree != tree || tree.Version != version)) { ScanChanged(); return; }
                if (row.Folder == null || Safety.CanDelete(tree, row.Folder.Node, out string reason)) jobs.Add(new Job { Row = row });
                else kept.Add(row.Path + " - " + SafetyReasons.Say(reason, Words.Get));
            }
            if (jobs.Count == 0)
            {
                Dialogs.Info(_main, Words.Get("Protected"), string.Join("\n", kept));
                return;
            }
            // asked again now: an app may have been started or closed since the sizes were measured
            using (Loading.Begin(this, Words.Get("Checking what goes"), delayBar: true))
            {
                try
                {
                    await Task.Run(() =>
                    {
                        foreach (var job in jobs)
                            if (job.Row.Folder is DevFolder folder) job.Reviewed = ScannedDelete.Review(tree, folder.Node, folder.Path);
                            else job.Row.Blocked = InUse(job.Row);
                    });
                }
                catch (Exception ex) { Dialogs.Info(_main, Words.Get("Review the build folders again"), CopyStatus.Reason(ex.Message)); return; }
            }
            bool AllBlocked()
            {
                foreach (var job in jobs.Where(job => job.Row.Blocked)) job.Row.Changed();
                jobs.RemoveAll(job => job.Row.Blocked);
                if (jobs.Count > 0) return false;
                var app = asked.First(row => row.Blocked).Item;
                Dialogs.Info(_main, string.Format(Words.Get("Close {0} first"), app.BlockingName),
                    string.Format(Words.Get("{0} is running and is using these files. Close it completely, then clean again."), app.BlockingName));
                Later();
                return true;
            }
            if (AllBlocked()) return;
            // the bin is counted now too; it is emptied, last of all, only if it holds no more than this then
            foreach (var bin in jobs.Where(job => job.Bin)) await CountBin(this, bin.Row.Item);
            jobs = jobs.OrderBy(job => job.Bin ? 2 : job.Row.Folder != null ? 1 : 0).ToList();
            if (!await _main.AnswerOn("clean")) { Later(); return; }
            foreach (var job in jobs)
            {
                (job.Bytes, job.Files) = Whole(job.Row);
                job.Part = job.Row.Part?.Copy();
            }
            if (!Ask(jobs, one ? null : Waiting(), kept.Count)) { Later(); return; }
#if TESTS
            if (Actions.Film != null) { Later(); return; }   // (a film asks the real question; what follows is its own command)
#endif
            using var turn = _main.ScheduleWork("clean", one ? string.Format(Words.Get("Clean {0}"), asked[0].Name) : Words.Get("Clean marked items"),
                operation: "clean-files", resource: MainWindow.WorkResource.FileChanges, shows: true);
            if (turn.Waiting)
            {
                _waits = turn;
                if (!await turn.Ready) return;
                await Task.Run(() => { foreach (var job in jobs) if (job.Row.Folder == null) job.Row.Blocked = InUse(job.Row); });   // (its app may have been started meanwhile)
                if (AllBlocked()) return;
            }
            if (jobs.Any(job => job.Row.Folder != null) && (_sourceTree != tree || tree.Version != version)) { ScanChanged(); return; }
            await Clear(jobs, tree);
        }

        // (a row's own action takes all of it, unless folders in it were picked)
        static (long, long) Whole(CleanRow row) => row.Part is FilePreview.FolderSelection part ? (part.Bytes, part.Files) : (Math.Max(0, row.Bytes), row.Files);

        /// <summary>An app that uses these files is running now.</summary>
        static bool InUse(CleanRow row) =>
#if TESTS
            NothingRunningForScreenshots ? row.Blocked :
#endif
            row.Item.Blocked;

        void ScanChanged() => _main.Toast(Words.Get("The scan changed. Select the build folders again."));

        /// <summary>The one question of a run, with every item in it and every folder that is touched.</summary>
        /// <param name="waiting">Marked, but left out because an app is running.</param>
        /// <param name="kept">Build folders that are protected.</param>
        bool Ask(List<Job> jobs, List<CleanRow> waiting, int kept)
        {
            var largest = jobs.OrderByDescending(job => job.Bytes).ToList();
            var rows = largest.ConvertAll(job => job.Row);
            long bytes = jobs.Sum(job => job.Bytes), files = jobs.Sum(job => job.Files);
            string title = rows.Count == 1 ? string.Format(Words.Get(rows[0].Folder != null ? "Delete {0}?" : "Clean {0}?"), rows[0].Name) : string.Format(Words.Get("Clean about {0}?"), Format.Bytes(bytes));
            var said = new List<string> { Words.Get("They are deleted permanently and do not go to the Recycle Bin.") };
            if (rows.FirstOrDefault(row => row.Item?.PreviewTempFiles == true) is CleanRow temp)
                said.Add(string.Format(Words.Get("Of the temporary files, only those created and last changed at least {0} hours ago are deleted."), temp.Item.MinAge.TotalHours.ToString("0.##")));
            else if (rows.Count == 1 && rows[0].Item?.MinAge > TimeSpan.Zero) said.Add(rows[0].AgeRule);
            if (rows.Any(row => row.Folder != null))
                said.Add(Words.Get("Build folders go with everything in them. Your build tools make them again the next time you build or restore, but not files you saved there yourself."));

            var places = PlaceRows(rows);
            // one item is told by its folders, build folders by themselves, and several items by both
            int first = rows.Count == 1 ? 0 : rows.Count, second = rows.Count > 1 && rows.All(row => row.Folder != null) ? 0 : places.Count;
            var items = new ReviewTable.Items(first + second, i => i < first ? ItemRow(largest[i]) : places[i - first], Words.Get(first == 0 ? "What goes" : "What it is"), detailIsSize: false)
            {
                Largest = largest[0].Bytes, Counted = true, OnDisk = true,
                Summary = string.Format(Words.Get("{0} with {1}."), rows.Count == 1 ? Format.Bytes(bytes) : ToolList.Count(rows.Count, "item", "items"), ToolList.Count(files, "file", "files")),
            };
            if (first > 0 && second > 0)
            {
                items.Parts.Add((Words.Get("Items"), 0, first));
                items.Parts.Add((Words.Get("Folders"), first, second));
            }
            var warn = new List<string>();
            if (waiting?.Count > 0) warn.Add(string.Format(Words.Get("Skipped because the app is running: {0}"), string.Join(", ", waiting.Select(row => row.Name + " (" + Format.Bytes(row.Bytes) + ")"))));
            if (kept > 0) warn.Add(string.Format(Words.Get("{0} protected folders will be skipped."), kept.ToString("N0")));
            if (warn.Count > 0) items.Warning = string.Join("\n", warn);
            return Dialogs.Confirm(_main, title, string.Join(" ", said), Words.Get("Delete permanently"), danger: true, review: true, items: items);
        }

        static ReviewTable.Row ItemRow(Job job)
        {
            var row = new ReviewTable.Row(job.Row.Path ?? "", true, job.Row.What, bytes: job.Bytes, name: job.Row.Name) { FileCount = job.Files, Box = job.Row.Box };
            if (job.Row.Review) row.DetailInk = "Warning";
            return row;
        }

        static ReviewTable.Items PlacesOf(CleanRow row)
        {
            var places = PlaceRows(new[] { row });
            return new ReviewTable.Items(places.Count, i => places[i], Words.Get("What goes"), detailIsSize: false);
        }

        /// <summary>Every folder these rows touch, and what of it goes.</summary>
        static List<ReviewTable.Row> PlaceRows(IEnumerable<CleanRow> rows)
        {
            var places = new List<ReviewTable.Row>();
            foreach (var row in rows)
            {
                int first = places.Count;
                Add(row);
                for (int i = first; i < places.Count; i++) places[i].Box = row.Box;
            }
            return places;

            void Add(CleanRow row)
            {
                if (row.Folder != null) { places.Add(new ReviewTable.Row(row.Path, true, Words.Get("The folder and everything in it"), bytes: row.Bytes) { FileCount = row.Files }); return; }
                if (row.Part is FilePreview.FolderSelection part)
                {
                    foreach (var (folder, include) in part.Rules)
                        places.Add(new ReviewTable.Row(folder.Path, true, Words.Get(include ? "Include" : "Exclude"), stays: !include, bytes: folder.Bytes));
                    return;
                }
                var item = row.Item;
                string what = item.Action == CleanupAction.EmptyRecycleBin ? Words.Get("Everything in it, on all drives") :
                    !string.IsNullOrEmpty(item.FilePattern) ? string.Format(Words.Get("Files named {0}"), item.FilePattern) :
                    item.MinAge > TimeSpan.Zero ? string.Format(Words.Get("Files at least {0} hours old"), item.MinAge.TotalHours.ToString("0.##")) : Words.Get("Files in it and in its subfolders");
                if (item.ExcludeDirs != null) what += ", " + string.Format(Words.Get("not in {0}"), string.Join(", ", item.ExcludeDirs));
                if (item.Folders.Count == 0) places.Add(new ReviewTable.Row("", true, what, name: row.Name));
                foreach (string folder in item.Folders) places.Add(new ReviewTable.Row(folder.TrimEnd('\\'), true, what));
            }
        }

        /// <summary>The run itself, with its card: which item is being cleaned, how far along it is, and a file that just went.</summary>
        async Task Clear(List<Job> jobs, FileTree tree)
        {
            using var items = jobs.Any(job => job.Row.Item != null) ? Actions.History("Cleanup") : null;
            using var builds = jobs.Any(job => job.Row.Folder != null) ? Actions.History("Build folders") : null;
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Removed(string path)
            {
                string folder = FileTree.FolderOf(path);
                lock (changed) changed.Add(folder);
            }
            var cleaning = new CleanupRunner.Progress { Removed = (path, size) => { items.Record(FileHistory.Deleted, path, size); Removed(path); } };
            var deleting = new FastDelete.Progress { Removed = (path, size) => { builds.Record(FileHistory.Deleted, path, size); Removed(path); } };
            var stop = new CancellationTokenSource();
            var pause = new WorkPause();
            if (items != null) items.Pause = pause;
            if (builds != null) builds.Pause = pause;
            var clock = Stopwatch.StartNew();
            string drive = jobs.Where(job => job.Row.Path != null).GroupBy(job => char.ToUpperInvariant(job.Row.Path[0])).OrderByDescending(on => on.Sum(job => job.Bytes)).FirstOrDefault()?.First().Row.Path;
            VolumeInfo room = null;
            long expected = Math.Max(1, jobs.Sum(job => job.Bytes));
            int index = 0;
            string Step() => string.Format(jobs.Count > 1 ? Words.Get("Cleaning {0} ({1} of {2})…") : Words.Get("Cleaning {0}…"), jobs[index].Row.Name, index + 1, jobs.Count);
            using var busy = _main.ShowBusy("clean", Step(), stop.Cancel, holdsResults: false, pause: pause, about: Words.Get("Files that are in use stay where they are."));
            // the list and the strip under it: a measurement would count what is being removed
            busy.Holds(Top, Items, Strip, Folders);
            busy.Update(null, 0, Words.Get("Listing what can go…"));
            var wash = !Settings.Current.WashAway ? null : new Washing(jobs.ConvertAll(job => (job.Row.Name, job.Bytes, drive != null && job.Row.Path?.StartsWith(drive.Substring(0, 2), StringComparison.OrdinalIgnoreCase) == true, job.Row.Hue)))
            {
                Height = _main.ActualHeight < 760 ? 160 : 210, Runs = () => !pause.Paused && !stop.IsCancellationRequested,
            };
            if (wash != null) busy.Shows(wash);
            int washed = 0;
            long taken = 0;
            // (of an item that is done all is gone, but for what stayed because it is in use)
            void Wash(int upTo)
            {
                for (; washed < upTo; washed++, taken = 0)
                    wash.Take(washed, (jobs[washed].Failed > 0 || jobs[washed].Why != null || !jobs[washed].Done ? jobs[washed].Freed : jobs[washed].Bytes) - taken);
            }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            timer.Tick += (s, e) =>
            {
                long files = Interlocked.Read(ref cleaning.Files) + Interlocked.Read(ref deleting.Files), bytes = Interlocked.Read(ref cleaning.Bytes) + Interlocked.Read(ref deleting.Bytes);
                string file = jobs[index].Row.Folder?.Path ?? cleaning.Current;
                busy.Update(stop.IsCancellationRequested ? null : Step(), Math.Min(1, (Interlocked.Read(ref cleaning.Handled) + Interlocked.Read(ref deleting.Bytes)) / (double)expected),
                    (files == 1 ? ToolList.Count(1, "file", "files") + ", " + string.Format(Words.Get("{0} freed"), Format.Bytes(bytes))
                        : string.Format(Words.Get("{0} files removed, {1} freed"), files.ToString("N0"), Format.Bytes(bytes))) + (file.Length > 0 ? "\n" + ShortPath(file, 68) : ""));
                if (wash == null) return;
                wash.Drive = room;
                Wash(index);
                long now = Math.Max(0, bytes - jobs[index].Before) - taken;
                if (now <= 0 || washed != index) return;
                taken += now;
                wash.Take(index, now);
            };
            timer.Start();
            IntPtr hwnd = new WindowInteropHelper(_main).Handle;
            long Gone() => Interlocked.Read(ref cleaning.Bytes) + Interlocked.Read(ref deleting.Bytes);
            var run = Task.Run(() => WorkPause.Run(pause, () =>
            {
                try
                {
                    if (drive != null) room = VolumeInfo.ForPath(drive);
                    for (int i = 0; i < jobs.Count; i++)
                    {
                        WorkPause.Point(stop.Token);
                        if (stop.IsCancellationRequested) break;
                        index = i;
                        long gone = jobs[i].Before = Gone();
                        try
                        {
                            if (jobs[i].Row.Folder != null) DeleteBuild(jobs[i], tree, deleting, stop.Token);
                            else CleanItem(jobs[i], hwnd, cleaning, items, stop.Token);
                        }
                        // files removed before a stop stay removed: say what was really freed
                        catch (OperationCanceledException)
                        {
                            jobs[i].Freed = Gone() - gone;
                            jobs[i].Stopped = true;
                        }
                        // one that cannot be cleaned says why in the result, and the others go on
                        catch (Exception ex) when (!(ex is OutOfMemoryException))
                        {
                            if (!(ex is System.IO.IOException || ex is UnauthorizedAccessException)) App.WriteCrash("clean " + jobs[i].Row.Name, ex);
                            jobs[i].Freed = Gone() - gone;
                            jobs[i].Failed = 1;
                            jobs[i].Why = CopyStatus.Reason(ex.Message);
                        }
                        jobs[i].Done = true;
                    }
                }
                catch (OperationCanceledException) { }
            }));
            try { await run; }
            finally { timer.Stop(); }
            var took = pause.Without(clock.Elapsed);
            bool stopped = stop.IsCancellationRequested;
            if (wash != null && !stopped)
            {
                wash.Drive = room;
                Wash(jobs.Count);
                await wash.Finish();
            }
            busy.Dispose();
            await Tell(jobs, tree, drive, room?.FreeBytes ?? 0, took, stopped);
            if (jobs.Any(j => j.Bin && j.Done && j.Why == null)) changed.UnionWith(MainWindow.ChangedBins());
            if (changed.Count > 0) _main.RefreshAfterFileChanges(changed);
        }

        static void CleanItem(Job job, IntPtr hwnd, CleanupRunner.Progress progress, FileHistory history, CancellationToken stop)
        {
            var item = job.Row.Item;
            var result = job.Bin ? EmptyBinToo(item, hwnd, progress, history) : job.Part?.Clean(stop, progress) ?? CleanupCatalog.Clean(item, stop, progress);
            job.Freed = result.Bytes;
            job.Failed = result.Failed;
            if (result.Errors.Contains(BinChanged)) job.Why = Words.Get(BinChanged);
        }

        static void DeleteBuild(Job job, FileTree tree, FastDelete.Progress progress, CancellationToken stop)
        {
            var folder = job.Row.Folder;
            var result = ScannedDelete.Remove(tree, folder.Node, folder.Path, job.Reviewed, progress, stop, FastDelete.DefaultThreads(folder.Path));
            job.RootRemoved = result.RootRemoved;
            // (what is hard-linked elsewhere was not freed)
            job.Freed = result.RootRemoved ? folder.Reclaimable : Math.Min(folder.Reclaimable, result.Bytes);
            if (result.RootRemoved) return;
            job.Stopped = stop.IsCancellationRequested;
            job.Failed = result.Errors;
            job.Why = stop.IsCancellationRequested ? null : result.ErrorSamples.Select(CopyStatus.Reason).FirstOrDefault();
        }

        /// <summary>
        /// The Recycle Bin, as one step of a run (Windows empties it in one call).  Counted again first: what went into the bin
        /// while the other items were cleaned was not in the list that was agreed to, so the bin is then left as it is, and the
        /// result says so.
        /// </summary>
        static CleanupRunner.Result EmptyBinToo(CleanupItem bin, IntPtr hwnd, CleanupRunner.Progress progress, FileHistory history)
        {
            var result = new CleanupRunner.Result();
            long files = bin.Files, bytes = bin.Bytes;
            CleanupCatalog.Measure(bin, null, CancellationToken.None, Words.Get);
            if (BinGrew(bin, files, bytes))
            {
                result.Errors.Add(BinChanged);
                return result;
            }
            if (RecycleBins.Empty(hwnd, bin.SilentDrives))
            {
                history.Record(FileHistory.Emptied, "Recycle Bin");
                result.Bytes = Math.Max(0, bin.Bytes);
                result.Files = (int)Math.Min(int.MaxValue, Math.Max(0, bin.Files));
                Interlocked.Add(ref progress.Bytes, result.Bytes);
                Interlocked.Add(ref progress.Handled, result.Bytes);
            }
            return result;
        }

        /// <summary>A path cut in the middle, so both the drive and the file name stay readable in a narrow box.</summary>
        static string ShortPath(string path, int max)
        {
            if (path.Length <= max) return path;
            int tail = max * 2 / 3;
            return path.Substring(0, NameText.Whole(path, max - tail - 1, -1)) + "…" + path.Substring(NameText.Whole(path, path.Length - tail, 1));
        }

        /// <summary>After the run: the scan without what went, the rows measured again, and the result beside the list.</summary>
        async Task Tell(List<Job> jobs, FileTree tree, string drive, long before, TimeSpan took, bool stopped)
        {
            var done = jobs.Where(job => job.Done).ToList();
            // (one that was stopped half way stays marked, as what was not reached; which folders were chosen in it is no longer known)
            foreach (var job in done.Where(job => !job.Stopped || job.Part != null || job.Row.Part != null)) job.Row.Mark(false);
            var gone = done.Where(job => job.RootRemoved).ToList();
            foreach (var job in gone)
                if (tree.IsAlive(job.Row.Folder.Node)) tree.Remove(job.Row.Folder.Node);
            var open = AppState.I.Tree;
            if (gone.Count > 0 && tree == open) AppState.I.NotifyDataChanged();
            await AppState.I.TakeOff(gone.Select(job => job.Row.Path).ToList());

            long freed = done.Sum(job => job.Freed);
            _drives.Forget();
            Folders.Stop();
            bool narrow = !Panes.SideShown && jobs.Count == 1 && !stopped && done.All(job => job.Why == null);
            if (narrow)   // (a short word is enough where the result would take the list's place)
                _main.Toast(jobs[0].Failed > 0 ? string.Format(Words.Get("Freed {0}. {1} files could not be removed. Press F5 to update the charts."), Format.Bytes(freed), jobs[0].Failed.ToString("N0"))
                    : string.Format(Words.Get("Freed {0}"), Format.Bytes(freed)), kind: jobs[0].Failed > 0 ? NoteKind.Problem : NoteKind.Done);
            else
            {
                _result = new CleanupOutcome.Result
                {
                    Took = took, Stopped = stopped, Drive = drive, FreeBefore = before,
                    More = stopped ? Words.Get("What was not reached is still marked.") : null,
                    ChartsAreOld = open != null && done.Any(job => job.Row.Folder == null && job.Freed > 0 && job.Row.Path != null && open.FindByPath(job.Row.Path) >= 0),
                };
                foreach (var job in done) _result.Lines.Add(new CleanupOutcome.Line(job.Row, job.Freed, job.Failed, job.Why));
                Outcome.Show(_result, _drives);
                CloseChosen_Click(null, null);
                if (!IsVisible) _main.Toast(string.Format(Words.Get("Freed {0}"), Format.Bytes(freed)), kind: NoteKind.Done);
            }
            ShowSide();
            if (done.Any(job => job.Row.Folder != null)) FindBuilds(force: true);
            await Remeasure(done.Where(job => job.Row.Item != null).Select(job => job.Row).ToList());
        }
    }
}
