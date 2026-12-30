using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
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
        const string BinChanged = "More items were moved to the Recycle Bin during the cleanup, so it was not emptied. Empty it again to see what it contains now.";
        const string WindowsBin = "Windows empties the Recycle Bin in one step, so this cannot be paused or stopped.";

        /// <summary>What goes in a run: a row, and for a build folder how it was when it was asked about.</summary>
        sealed class Job
        {
            internal CleanRow Row;
            /// <summary>The folders chosen in it when it was asked about: the marks can change while the run waits its turn.  None: all of it.</summary>
            internal FilePreview.FolderSelection Part;
            internal ScannedDelete.Stamp Reviewed;
            internal bool Bin => Row.Item?.Action == CleanupAction.EmptyRecycleBin;
            internal RecycleBins Bins;
            internal long Bytes, Files;
            /// <summary>The files a rule of a cleaning list came to for the question: these go, and no others.</summary>
            internal CleanupRunner.RuleFiles Listed;
            /// <summary>The entries of the registry it came to, and the backup and removal it shares with the others of the run.</summary>
            internal List<WinappRegistry.Entry> Entries;
            internal RegistryRun Registry;
            // what came of it
            internal int Removed;     // entries of the registry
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
                case CleanupAction.CleanFolders or CleanupAction.CleanRegistry when row.NeedsRights:
                    if (Dialogs.Confirm(_main, Words.Get("Administrator rights needed"), string.Format(Words.Get("Cleaning \"{0}\" needs administrator rights. Restart SpaceTide as administrator?"), row.Name), Words.Get("Restart as administrator")))
                        _main.RestartAsAdmin();
                    return;
                case CleanupAction.CleanFolders or CleanupAction.CleanRegistry:
                    await Run(new[] { row });
                    return;
                case CleanupAction.EmptyRecycleBin:
                    await EmptyBin(row);
                    return;
                case CleanupAction.RunCommand:
                    if (it.CommandElevated && !Dialogs.Confirm(_main, row.Name, Words.Get(it.Description) + "\n\n" + Words.Get("Windows will ask for administrator permission, and a separate window shows the progress."), row.Act.TrimEnd('…')))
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

        /// <summary>Explorer asks the same question, even before the rest of Cleanup has loaded.</summary>
        internal Task ReviewBin() => EmptyBin(null);

        async Task EmptyBin(CleanRow row)
        {
            if (_asked) { SayQueued(); return; }
            _asked = true;
            try
            {
                if (row == null) _main.OpenAt("clean");
                // A measurement already in progress can still be writing to the page's row. Review a separate count.
                var bin = row?.Item ?? CleanupCatalog.RecycleBin();
                if (await EmptyBin(_main, this, "clean", bin, row == null ? null : row.Changed, turn => _waits = turn) is not bool emptied) return;
                row ??= _rows.Find(r => r.Item?.Action == CleanupAction.EmptyRecycleBin);
                if (row == null || row.Measuring) return;
                if (emptied) row.Mark(false);
            }
            finally
            {
                _asked = false;
                if (_items == null && !_main.IsClosed && IsVisible) Load();
            }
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
            RecycleBins reviewed;
            while (true)
            {
                reviewed = await CountBin(page, bin, review: true);
                counted?.Invoke();
                if (!await main.AnswerOn(key)) { turn?.Dispose(); return null; }
                long files = reviewed.Files, bytes = reviewed.Bytes;
                if (bytes < 0 || files <= 0)
                {
                    turn?.Dispose();
                    if (bytes < 0) main.Toast(Words.Get("Could not empty the Recycle Bin"), kind: NoteKind.Failure);
                    else main.Toast(Words.Get("Nothing to clean right now"));
                    return false;
                }
                if (!ConfirmBin(main, files, bytes, reviewed.Silent == null ? null : bin.Note, reviewed.CanPause))
                { turn?.Dispose(); return null; }
                turn ??= main.ScheduleWork(key, string.Format(Words.Get("Clean {0}"), Words.Get(bin.Title)), operation: "clean-files", resource: MainWindow.WorkResource.FileChanges);
                waits?.Invoke(turn);
                if (!await turn.Ready) return null;
                await CountBin(page, bin);
                if (!reviewed.Changed(bin)) break;
            }
            using var _ = turn;
            if (bin.Files == 0) { main.Toast(Words.Get("Nothing to clean right now")); return false; }
            IntPtr hwnd = new WindowInteropHelper(main).Handle;
            bool? emptied;
            using (var history = Actions.History(key switch { "delete" => "Delete", "dupes" => "Duplicates", _ => "Cleanup" }))
            {
                emptied = await Emptying(main, key, reviewed.Bytes, reviewed.CanPause,
                    (progress, stop) => reviewed.Empty(hwnd, progress, stop), history);
                history.Stopped = emptied == null;
                NoteEmptied(history, reviewed, emptied == true);
            }
            main.RefreshAfterFileChanges(MainWindow.ChangedBins());
            if (emptied == true)
            {
                main.BinEmptied(reviewed.Silent);
                main.Toast(Words.Get("Recycle Bin emptied"), kind: NoteKind.Done);
            }
            return emptied == true;
        }

        /// <summary>What went is in the log too when the rest stayed: it was stopped, or a file is in use.</summary>
        internal static void NoteEmptied(FileHistory history, RecycleBins bins, bool all)
        {
            if (!all && bins.Gone == 0 && bins.Freed == 0) return;
            if (!all) history.Left += Math.Max(0, bins.Files - bins.Gone);
            history.Record(FileHistory.Emptied, "Recycle Bin", bins.Freed, bins.Gone.ToString(CultureInfo.InvariantCulture));
        }

        internal static bool ConfirmBin(MainWindow main, long files, long bytes, string note, bool canPause) =>
            Dialogs.Confirm(main, Words.Get("Empty the Recycle Bin?"), BinQuestion(files, bytes, note, canPause), Words.Get("Empty Recycle Bin"), danger: true, review: true);

        internal static string BinQuestion(long files, long bytes, string note, bool canPause)
        {
            string detail = ToolList.Say(files, "1 item ({1}) on all drives will be deleted permanently.", "{0} items ({1}) on all drives will be deleted permanently.", Format.Bytes(bytes));
            if (note != null) detail += "\n" + note;
            if (!canPause) detail += "\n" + Words.Get(WindowsBin);
            return detail;
        }

        internal static async Task<bool?> Emptying(MainWindow main, string key, long total, bool canPause,
            Func<CleanupRunner.Progress, CancellationToken, bool> empty, FileHistory history = null)
        {
            using var stop = new CancellationTokenSource();
            var pause = canPause ? new WorkPause() : null;
            if (history != null) history.Pause = pause;
            bool emptied;
            CleanupRunner.Progress progress;
            using (var busy = main.ShowBusy(key, Words.Get("Emptying the Recycle Bin…"), canPause ? stop.Cancel : (Action)null,
                holdsResults: false, pause: pause, about: EmptyingAbout(canPause)))
                (emptied, progress) = await EmptyWith(busy, total, pause, stop, empty);
            if (emptied) return true;
            bool stopped = stop.IsCancellationRequested;
            main.Toast(NotEmptied(progress, stopped), kind: stopped ? NoteKind.Info : NoteKind.Failure);
            return stopped ? null : false;
        }

        internal static string EmptyingAbout(bool canPause) => Words.Get(canPause ? "Files that are in use are skipped." : WindowsBin);

        /// <summary>What to say when not all of it went.</summary>
        internal static string NotEmptied(CleanupRunner.Progress progress, bool stopped)
        {
            if (stopped) return string.Format(Words.Get("Stopped - {0} freed so far"), Format.Bytes(progress.Bytes));
            string message = Words.Get("Could not empty the Recycle Bin");
            return progress.Files == 0 ? message : message + "\n" + RemovedText(progress.Files, progress.Bytes);
        }

        /// <summary>Empties it while the card says how far it is.</summary>
        internal static async Task<(bool Emptied, CleanupRunner.Progress Progress)> EmptyWith(Controls.BusyCard busy, long total, WorkPause pause,
            CancellationTokenSource stop, Func<CleanupRunner.Progress, CancellationToken, bool> empty)
        {
            var watch = Stopwatch.StartNew();
            var recent = new CopyStatus.Recent();
            var progress = new CleanupRunner.Progress();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (s, e) =>
            {
                long bytes = Interlocked.Read(ref progress.Bytes);
                long files = Interlocked.Read(ref progress.Files);
                var rate = recent.Rate(0, Math.Max(0.05, (watch.Elapsed - pause.Held).TotalSeconds), bytes, files);
                busy.Update(null, total > 0 ? Math.Min(1, Interlocked.Read(ref progress.Handled) / (double)total) : -1,
                    RemovedText(files, bytes), CopyStatus.Speed(0, rate.Files, files));
            };
            if (pause != null) timer.Start();
            bool emptied;
            try
            {
                emptied = await Task.Run(() => WorkPause.Run(pause, () => empty(progress, stop.Token)));
            }
            catch (OperationCanceledException) { emptied = false; }
            catch (Exception ex) when (!(ex is OutOfMemoryException)) { App.WriteCrash("empty bin", ex); emptied = false; }
            finally { timer.Stop(); }
            return (emptied, progress);
        }

        static string RemovedText(long files, long bytes) => files == 1
            ? ToolList.Count(1, "file", "files") + ", " + string.Format(Words.Get("{0} freed"), Format.Bytes(bytes))
            : string.Format(Words.Get("{0} files removed, {1} freed"), files.ToString("N0"), Format.Bytes(bytes));

        static async Task<RecycleBins> CountBin(FrameworkElement page, CleanupItem bin, bool review = false)
        {
            using (Loading.Begin(page, Words.Get("Checking the Recycle Bin"), delayBar: true))
                return await Task.Run(() => Counted(bin, review));
        }

        internal static RecycleBins Counted(CleanupItem bin, bool review)
        {
            CleanupCatalog.Measure(bin, null, CancellationToken.None, Words.Get);
            return review ? new RecycleBins(bin) : null;
        }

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
                catch (Exception ex) { Dialogs.Info(_main, Words.Get("Review the build folders again"), CopyStatus.Sentence(ex.Message)); return; }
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
            if (!await ListRules(jobs)) { Later(); return; }
            // the bin is counted now too; it is emptied, last of all, only if it holds no more than this then
            foreach (var bin in jobs.Where(job => job.Bin))
            {
                bin.Bins = await CountBin(this, bin.Row.Item, review: true);
                if (bin.Bins.Bytes < 0)
                {
                    _main.Toast(Words.Get("Could not empty the Recycle Bin"), kind: NoteKind.Failure);
                    Later();
                    return;
                }
            }
            jobs = jobs.OrderBy(job => job.Bin ? 3 : job.Entries != null ? 2 : job.Row.Folder != null ? 1 : 0).ToList();
            if (!await _main.AnswerOn("clean")) { Later(); return; }
            foreach (var job in jobs)
            {
                (job.Bytes, job.Files) = job.Bin ? (job.Bins.Bytes, (long)job.Bins.Files) : job.Listed != null ? (job.Listed.Bytes, job.Listed.Count) : job.Entries != null ? (0, 0) : Whole(job.Row);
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
            if (jobs.All(job => job.Entries != null)) return AskKeys(jobs, waiting);
            var largest = jobs.OrderByDescending(job => job.Bytes).ToList();
            var rows = largest.ConvertAll(job => job.Row);
            long bytes = jobs.Sum(job => job.Bytes), files = jobs.Sum(job => job.Files);
            string title = rows.Count == 1 ? string.Format(Words.Get(rows[0].Folder != null ? "Delete {0}?" : "Clean {0}?"), rows[0].Name) : string.Format(Words.Get("Clean about {0}?"), Format.Bytes(bytes));
            var said = new List<string> { Words.Get("They are deleted permanently and do not go to the Recycle Bin.") };
            if (rows.FirstOrDefault(row => row.Item?.PreviewTempFiles == true) is CleanRow temp)
                said.Add(string.Format(Words.Get("Of the temporary files, only those created and last changed at least {0} hours ago are deleted."), temp.Item.MinAge.TotalHours.ToString("0.##")));
            else if (rows.Count == 1 && rows[0].Item?.MinAge > TimeSpan.Zero) said.Add(rows[0].AgeRule);
            if (rows.Any(row => row.Folder != null))
                said.Add(Words.Get("Build folders are deleted with all of their contents. Your build tools recreate them the next time you build or restore, but not files you saved there yourself."));

            var listed = new ListedRows(jobs);
            if (listed.Entries > 0) said.Add(Words.Get("SpaceTide saves a backup of the registry entries first."));

            var places = PlaceRows(rows);
            // one item is told by its folders, build folders by themselves, and several items by both
            int first = rows.Count == 1 ? 0 : rows.Count, second = rows.Count > 1 && rows.All(row => row.Folder != null) ? 0 : places.Count;
            var items = new ReviewTable.Items(first + second + listed.Count, i => i < first ? ItemRow(largest[i]) : i < first + second ? places[i - first] : listed[i - first - second], Words.Get(first == 0 ? "Contents" : "Description"), detailIsSize: false)
            {
                Largest = largest[0].Bytes, Counted = true, OnDisk = true,
                Summary = string.Format(Words.Get("{0} with {1}."), rows.Count == 1 ? Format.Bytes(bytes) : ToolList.Count(rows.Count, "item", "items"),
                    listed.Entries == 0 ? ToolList.Count(files, "file", "files") : string.Format(Words.Get("{0} and {1}"), ToolList.Count(files, "file", "files"), ToolList.Count(listed.Entries, "registry entry", "registry entries"))),
            };
            if (second > 0 && first + listed.Count > 0)
            {
                if (first > 0) items.Parts.Add((Words.Get("Items"), 0, first));
                items.Parts.Add((Words.Get("Folders"), first, second));
            }
            listed.AddTo(items.Parts, first + second);
            var warn = WhatListsWarn(jobs);
            foreach (var job in jobs)
            {
                if (job.Bins?.Silent != null) warn.Add(job.Row.Item.Note);
                if (job.Bins?.CanPause == false) warn.Add(Words.Get(WindowsBin));
            }
            if (waiting?.Count > 0) warn.Add(string.Format(Words.Get("Skipped because the app is running: {0}"), string.Join(", ", waiting.Select(row => row.Name + " (" + Format.Bytes(row.Bytes) + ")"))));
            if (kept > 0) warn.Add(string.Format(Words.Get("{0} protected folders will be skipped."), kept.ToString("N0")));
            if (warn.Count > 0) items.Warning = string.Join("\n", warn);
            return Dialogs.Confirm(_main, title, string.Join(" ", said), Words.Get("Delete permanently"), danger: true, review: true, items: items);
        }

        static ReviewTable.Row ItemRow(Job job)
        {
            var row = new ReviewTable.Row(job.Row.Path ?? "", true, job.Row.What, bytes: job.Entries != null ? -1 : job.Bytes, name: job.Row.Name) { FileCount = job.Entries != null ? -1 : job.Files, Box = job.Row.Box, Sign = job.Entries != null ? job.Row.Icon : null };
            if (job.Row.Review) row.DetailInk = "Warning";
            return row;
        }

        static ReviewTable.Items PlacesOf(CleanRow row)
        {
            var places = PlaceRows(new[] { row });
            return new ReviewTable.Items(places.Count, i => places[i], Words.Get("Contents"), detailIsSize: false);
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
                if (row.Rule != null)
                {
                    if (!row.Keys) AddPlaces(places, row.Rule);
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
            using var busy = _main.ShowBusy("clean", Step(), stop.Cancel, holdsResults: false, pause: pause, about: Words.Get("Files that are in use are skipped."));
            // the list and the strip under it: a measurement would count what is being removed
            busy.Holds(Top, Items, Strip, Folders, Lists);
            busy.Update(null, 0, Words.Get("Listing what can go…"));
            var wash = !Settings.Current.WashAway || jobs.All(job => job.Entries != null) ? null : new Washing(jobs.ConvertAll(job => (job.Row.Name, job.Bytes, drive != null && job.Row.Path?.StartsWith(drive.Substring(0, 2), StringComparison.OrdinalIgnoreCase) == true, job.Row.Hue)))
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
                    RemovedText(files, bytes) + (file.Length > 0 ? "\n" + ShortPath(file, 68) : ""));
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
                        long gone = jobs[i].Before = Gone();
                        index = i;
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
                            jobs[i].Why = CopyStatus.Sentence(ex.Message);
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
            if (items != null) items.Stopped = stopped;
            if (builds != null) builds.Stopped = stopped;
            if (wash != null && !stopped)
            {
                wash.Drive = room;
                Wash(jobs.Count);
                await wash.Finish();
            }
            busy.Dispose();
            await Tell(jobs, tree, drive, room?.FreeBytes ?? 0, took, stopped);
            if (jobs.Any(j => j.Bin && j.Done)) changed.UnionWith(MainWindow.ChangedBins());
            if (changed.Count > 0) _main.RefreshAfterFileChanges(changed);
        }

        static void CleanItem(Job job, IntPtr hwnd, CleanupRunner.Progress progress, FileHistory history, CancellationToken stop)
        {
            var item = job.Row.Item;
            if (job.Entries != null) { job.Registry.Remove(job, history, stop); return; }
            var result = job.Bin ? EmptyBinToo(job, hwnd, progress, history, stop) : job.Listed != null ? job.Listed.Clean(stop, progress) : job.Part?.Clean(stop, progress) ?? CleanupCatalog.Clean(item, stop, progress);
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
            job.Why = stop.IsCancellationRequested ? null : result.ErrorSamples.Select(CopyStatus.Sentence).FirstOrDefault();
        }

        // The bin goes last. Recheck against the counts and drives approved in the question.
        static CleanupRunner.Result EmptyBinToo(Job job, IntPtr hwnd, CleanupRunner.Progress progress, FileHistory history, CancellationToken stop)
        {
            var result = new CleanupRunner.Result();
            var bin = job.Row.Item;
            CleanupCatalog.Measure(bin, null, stop, Words.Get);
            if (job.Bins.Changed(bin))
            {
                result.Errors.Add(BinChanged);
                return result;
            }
            if (bin.Files <= 0) return result;
            progress.Current = "";
            long before = progress.Bytes, files = progress.Files;
            bool emptied = false;
            try { emptied = job.Bins.Empty(hwnd, progress, stop); }
            finally { NoteEmptied(history, job.Bins, emptied); }
            if (emptied)
            {
                if (!job.Bins.CanPause)
                {
                    Interlocked.Add(ref progress.Bytes, bin.Bytes);
                    Interlocked.Add(ref progress.Handled, bin.Bytes);
                    Interlocked.Add(ref progress.Files, bin.Files);
                }
            }
            else job.Why = Words.Get("Could not empty the Recycle Bin");
            result.Files = (int)Math.Min(int.MaxValue, progress.Files - files);
            result.Bytes = progress.Bytes - before;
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
            // (files in use stay with every cleanup, and are no error)
            if (done.Exists(job => job.Why != null)) ErrorLog.Add("clean", Words.Get("Not everything was removed"), done.Where(job => job.Why != null).Select(job => (job.Row.Path ?? job.Row.Name, job.Why)));
            _drives.Forget();
            Folders.Stop();
            bool narrow = !Panes.SideShown && jobs.Count == 1 && !stopped && done.All(job => job.Why == null);
            if (narrow)   // (a short word is enough where the result would take the list's place)
                _main.Toast(jobs[0].Failed > 0 ? string.Format(Words.Get("Freed {0}. Files that could not be removed: {1}."), Format.Bytes(freed), jobs[0].Failed.ToString("N0"))
                    : jobs[0].Entries != null ? ToolList.Say(jobs[0].Removed, "Removed 1 registry entry", "Removed {0} registry entries")
                    : string.Format(Words.Get("Freed {0}"), Format.Bytes(freed)), kind: jobs[0].Failed > 0 ? NoteKind.Problem : NoteKind.Done);
            else
            {
                _result = new CleanupOutcome.Result
                {
                    Took = took, Stopped = stopped, Drive = drive, FreeBefore = before,
                    More = stopped ? Words.Get("Items that were not reached are still marked.") : null,
                    Entries = done.Sum(job => job.Removed), Backup = jobs.Select(job => job.Registry?.Backup).FirstOrDefault(file => file != null),
                    ChartsAreOld = open != null && done.Any(job => job.Row.Folder == null && job.Freed > 0 && job.Row.Path != null && open.FindByPath(job.Row.Path) >= 0),
                };
                foreach (var job in done) _result.Lines.Add(new CleanupOutcome.Line(job.Row, job.Freed, job.Failed, job.Why) { Entries = job.Removed });
                Outcome.Show(_result, _drives);
                _listsOpen = false;
                CloseChosen_Click(null, null);
                if (!IsVisible) _main.Toast(string.Format(Words.Get("Freed {0}"), Format.Bytes(freed)), kind: NoteKind.Done);
            }
            ShowSide();
            if (done.Any(job => job.Row.Folder != null)) FindBuilds(force: true);
            await Remeasure(done.Where(job => job.Row.Item != null).Select(job => job.Row).ToList());
        }
    }
}
