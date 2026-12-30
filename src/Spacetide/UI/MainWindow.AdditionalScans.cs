using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>A scan at work. One is shown as it fills, the others stand in the list of tasks; it goes on while it
        /// moves from one to the other. Everything but the scan itself happens on the window's thread.</summary>
        internal class RunningScan
        {
            internal readonly ScanOptions Options;
            internal readonly ScanProgress Progress;
            internal readonly CancellationTokenSource Stop = new CancellationTokenSource();
            internal readonly Stopwatch Clock = Stopwatch.StartNew();
            /// <summary>Null while it waits for its turn.</summary>
            internal Task<FileTree> Scan { get; private set; }
            /// <summary>Its time in the list of tasks.</summary>
            internal Task Behind = Task.CompletedTask;
            /// <summary>Its place in the queue while it goes from the page to the list or back: nobody else gets its drives meanwhile.</summary>
            internal WorkSlot Slot;
            TaskCompletionSource<bool> _wanted = new TaskCompletionSource<bool>();

            internal RunningScan(ScanOptions options, LiveScan live)
            {
                Options = options;
                Progress = new ScanProgress { Live = live, Pause = live.Drives.Pause ?? new WorkPause() };
            }

            internal Task<FileTree> Start()
            {
                var token = Stop.Token;
#if TESTS
                if (Scan == null) StartedForTests.Add(this);
#endif
                Progress.Live.Drives.Claimed = true;
                return Scan ??= Task.Run(() =>
                {
                    try { return ScanEngine.Scan(Options, Progress, token); }
                    finally { Progress.Live.Drives.Release(); }
                });
            }

#if TESTS
            internal static readonly List<RunningScan> StartedForTests = new List<RunningScan>();
#endif

            /// <summary>Asks whoever has it to pass it on. They wait for <see cref="Wanted"/> as well as for the scan, and
            /// then look at <see cref="Leaves"/> first.</summary>
            internal void LetGo() => _wanted.TrySetResult(true);
            internal Task Wanted => _wanted.Task;

            internal bool Leaves()
            {
                if (!Wanted.IsCompleted) return false;
                _wanted = new TaskCompletionSource<bool>();
                return true;
            }

            /// <summary>Which request to see it asked last: only that one may leave it to the list again.</summary>
            internal int WantedBy;
            internal bool Ended { get; private set; }

            internal void End()
            {
                Ended = true;
                Stop.Cancel();
                Stop.Dispose();
            }

            /// <summary>Stops it when nobody is there to hear of its end.</summary>
            internal async void Drop()
            {
                if (Ended) return;
                Ended = true;
                Stop.Cancel();
                try { if (Scan != null) await Scan; } catch { }
                Stop.Dispose();
                Progress.Live.Clear();
                Slot?.Dispose();
                Slot = null;
            }
        }

        RunningScan _shownScan;
        readonly Dictionary<string, RunningScan> _scansBehind = new Dictionary<string, RunningScan>(StringComparer.OrdinalIgnoreCase);

        internal bool ScanningDrives(List<VolumeInfo> drives)
        {
            bool OnDrive(string target) => ScanSet.Parts(target).Any(p => drives.Any(v => ScanSet.Contains(v.Root, p)));
            return AppState.I.IsScanning && OnDrive(_scanPath) || _refreshing && OnDrive(_quietTree?.Target ?? AppState.I.Tree?.Target)
                || _scansBehind.Keys.Any(OnDrive);
        }

        // ------------------------------------------------------------------ nothing is read twice at once

        static bool Meet(string[] some, string[] others) => some.Any(a => others.Any(b => ScanSet.Contains(a, b) || ScanSet.Contains(b, a)));

        /// <summary>The task at work, or before it in the queue, that reads a place this one reads too.</summary>
        WorkSlot Reader(WorkSlot slot) => slot.Reads == null || slot.AtWork ? null :
            _slots.TakeWhile(other => other != slot).Concat(_slots.SkipWhile(other => other != slot).Where(other => other.Reading))
                .FirstOrDefault(other => other != slot && other.Reads != null && Meet(slot.Reads, other.Reads));

        /// <param name="behind">Not the scan in view, nor one that waits to be.</param>
        WorkSlot ReaderOf(string place, bool behind = false) =>
            _slots.Find(slot => !slot.GivesWay && !(behind && slot.Resource == WorkResource.LiveBrowser) && slot.Reads != null && Array.Exists(slot.Reads, read => ScanSet.Contains(read, place)));

        /// <summary>Every drive and folder of it is in a scan that runs or waits for its turn: another would read them a second time.</summary>
        internal bool BeingScanned(string target) => !string.IsNullOrEmpty(target) && ScanSet.Parts(target).All(place => ReaderOf(place) != null);

        // A copy or a byte comparison keeps reading after the directory scan has finished.
        // Keep those reads out of the scan scheduler so they never masquerade as reusable scans.
        readonly List<LinuxRead> _linuxReads = new List<LinuxRead>();

        internal sealed class LinuxRead : IDisposable
        {
            readonly MainWindow _main;
            internal readonly HashSet<string> Distros = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            internal LinuxRead(MainWindow main)
            {
                _main = main;
                main._linuxReads.Add(this);
            }

            internal async Task<bool> Ready(bool move = false, CancellationToken token = default)
            {
                if (move || Distros.Count == 0)
                {
                    _main.Toast(Words.Get(Wsl.ReadOnlyNote));
                    return false;
                }
                foreach (string name in Distros)
                {
                    string issue = WslSessions.Current is { } sessions ? await sessions.OpenSession(name, start: false, token) : WslSessions.CannotOpen;
                    if (issue == null) continue;
                    _main.Toast(string.Format(Words.Get(issue), name), kind: NoteKind.Problem);
                    return false;
                }
                return true;
            }

            public void Dispose()
            {
                if (_main._linuxReads.Remove(this)) _main.ReadersChanged();
            }
        }

        internal LinuxRead ReadLinux(IEnumerable<string> paths)
        {
            LinuxRead read = null;
            string share = null;
            foreach (string path in paths)
            {
                if (!Wsl.ReadOnly(path) || share != null && path.StartsWith(share, StringComparison.OrdinalIgnoreCase)) continue;
                read ??= new LinuxRead(this);
                if (!Wsl.TryParse(path, out string name, out _)) { read.Distros.Clear(); break; }
                read.Distros.Add(name);
                // Later files from this share don't need their entire Linux path decoded.
                share = System.IO.Path.GetPathRoot(path)?.TrimEnd('\\') + "\\";
            }
            if (read != null) ReadersChanged();
            return read;
        }

        internal bool ReadingLinux(string root)
        {
            if (!Wsl.TryParse(root, out string name, out string folder)) return false;
            if (_linuxReads.Any(read => read.Distros.Contains(name))) return true;
            bool Overlaps(string path) => Wsl.TryParse(path, out string other, out string at) &&
                string.Equals(name, other, StringComparison.OrdinalIgnoreCase) &&
                (folder == "/" || at == "/" || folder == at || folder.StartsWith(at + "/", StringComparison.Ordinal) || at.StartsWith(folder + "/", StringComparison.Ordinal));
            return _slots.Any(slot => slot.Reads != null && Array.Exists(slot.Reads, Overlaps) ||
                slot.WorksOn != null && ScanSet.Parts(slot.WorksOn).Any(Overlaps));
        }

        /// <summary>The state of a place that a scan has, as the places of the scan in view say theirs.  Null: none has it.</summary>
        internal string ScanStateOf(string place, out bool behind)
        {
            var reader = ReaderOf(place, behind: true);
            behind = reader != null;
            reader ??= ReaderOf(place);
            return reader == null ? null : !reader.Reading ? "Queued" : !behind && _quietUpdate ? "Checking" : "Scanning";
        }

        /// <summary>What of a place is still to be scanned, when some of it is being scanned already: that is said. Null: nothing.</summary>
        /// <param name="whole">Its scan can be made with the busy ones left as they are.</param>
        string LeftToScan(string target, bool whole = false)
        {
            var parts = ScanSet.Parts(target);
            var busy = parts.Where(place => ReaderOf(place) != null).ToArray();
            if (busy.Length == 0) return target;
            bool all = busy.Length == parts.Length;
            Toast(string.Format(Words.Get(all ? "Already being scanned: {0}." : "Already being scanned: {0}. The others are scanned now."), PlaceNames(busy)));
            return all ? null : whole ? target : ScanSet.Canonical(parts.Except(busy));
        }

        /// <summary>The scan of several places that stands in for those left out of the next one of the same.</summary>
        static bool CanLeaveOut(string target)
        {
            if (!ScanSet.IsSet(target)) return false;
            var options = Settings.Current.ScanOptionsFor(target);
            return AppState.I.Trees.TryGetValue(target, out var tree) && tree.FactsByDrive != null && tree.Metric == options.Metric && tree.RecentDays == options.RecentDays &&
                string.Equals(tree.Target, target, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Goes on with a scan of several places that ended early: the drives its results have stay, where they are still the same ones, and
        /// the others are read.</summary>
        async Task FinishScan(string target)
        {
            var trees = AppState.I.Trees;
            if (!trees.ContainsKey(target) && ScanSet.IsSet(target) && !Settings.Disabled)
            {
                var metric = Settings.Current.LogicalSize ? SizeMetric.Logical : SizeMetric.OnDisk;
                int days = Settings.Current.RecentDays;
                var saved = await Task.Run(() => ScanCache.LoadComplete(target, metric, days, lacking: true));
                if (IsClosed) return;
                if (saved != null && !trees.ContainsKey(target)) RememberToolScan(saved, save: false);
            }
            if (!IsBusy && trees.TryGetValue(target, out var part) && part.MissingParts.Length > 0) await StartScanAsync(target, resultView: "home", extend: part);
            else await StartRequestedScan(target, resultView: "home");
        }

        /// <summary>A tool that reads places itself: true when no scan reads them, and it has them to itself from now on.  Else it waits for
        /// that scan, which may have found what the tool wants to know.</summary>
        /// <param name="slot">Its place in the queue, if it has one.</param>
        internal async Task<bool> ReadsAlone(WorkSlot slot, string target, CancellationToken token, Action waits = null)
        {
            var places = ScanSet.Parts(target);
            bool Read() => !IsClosed && _slots.Any(other => other != slot && other.Reading && Meet(other.Reads, places));
            if (!Read())
            {
                slot?.SetReads(target);
                return true;
            }
            waits?.Invoke();
            while (Read()) await Task.Delay(200, token);
            return false;
        }

#if TESTS
        /// <summary>Two tasks that read the same place at the same time: there must never be any.</summary>
        internal static readonly List<string> ReadTwiceForTest = new List<string>();
#endif
        // The buttons of Overview follow, those of a check that takes no time without a flicker.
        async void ReadersChanged()
        {
#if TESTS
            var reading = _slots.Where(slot => slot.Reading).ToArray();
            for (int i = 0; i < reading.Length; i++)
                for (int k = i + 1; k < reading.Length; k++)
                    if (Meet(reading[i].Reads, reading[k].Reads)) ReadTwiceForTest.Add(reading[i].Title + " / " + reading[k].Title);
#endif
            await Task.Delay(1);
            if (_quietUpdate && !_quietAsked) await Task.Delay(400);
            if (!IsClosed && InUse is Views.HomeView home) home.RefreshDriveCards();
        }

        internal async void ScanOverview(string target)
        {
            if (!string.IsNullOrEmpty(target)) await StartRequestedScan(target, resultView: "home");
        }

        // Another scan started from Overview leaves the first one in view.
        async Task StartRequestedScan(string path, ScanMethod method = ScanMethod.Auto, string folder = null, string selection = null, string resultView = null, bool full = false)
        {
            string target = ScanSet.Canonical(path);
            if (resultView != "home" && string.Equals(ActiveScan?.Target, target, StringComparison.OrdinalIgnoreCase) && _scanCts != null)
            {
                BrowseScan_Click(this, null);
                return;
            }
            bool shows = !_slots.Any(s => s.Resource == WorkResource.LiveBrowser);
            string left = LeftToScan(target, whole: shows && method == ScanMethod.Auto && CanLeaveOut(target));
            if (left == null) return;
            if (left != target) path = target = left;
            if (shows)
            {
                if (resultView == "home" && string.Equals(AppState.I.Tree?.Target, target, StringComparison.OrdinalIgnoreCase))
                    await RescanAsync(full, interactive: true);
                else
                    await StartScanAsync(path, method, folder, selection, forceFull: full, resultView: resultView);
                return;
            }
            var options = Settings.Current.ScanOptionsFor(target, method == ScanMethod.Auto ? (ScanMethod?)null : method);
            options.UseSavedDriveIndex = !full && method == ScanMethod.Auto && Settings.Current.ReopenLastScan;
            if (AppState.I.Trees.TryGetValue(target, out var earlier)) options.EarlierSet = earlier;
            var run = new RunningScan(options, CreateLiveScan(target));
            await (run.Behind = ScanBehind(run, "home"));
        }

        // Drives that were scanned for a search once: a scan that was stopped or failed does not come back with the next letter.
        readonly HashSet<string> _searchScans = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Drives that are searched in Commander and that no scan has are scanned behind it, each by itself: the search does not wait
        /// for it, looks into it when it is there, and Explore has it too.</summary>
        internal async void ScanForSearch(string[] places)
        {
#if TESTS
            if (ScansForSearchForTest != null) { ScansForSearchForTest.AddRange(places); return; }
            if (Views.HomeView.FakeDrives != null) return;
#endif
            // (a drive of another PC is not read whole for a few words)
            var local = await Task.Run(() => Views.FolderContents.Roots());
            foreach (string drive in local)
            {
                if (IsClosed || !places.Contains(drive, StringComparer.OrdinalIgnoreCase) || Views.PlaceFinder.Held(drive).Tree != null) continue;
                if (ReaderOf(drive) != null || !_searchScans.Add(drive)) continue;
                var options = Settings.Current.ScanOptionsFor(drive, null);
                options.UseSavedDriveIndex = Settings.Current.ReopenLastScan;
                var run = new RunningScan(options, CreateLiveScan(drive));
                run.Behind = ScanBehind(run, "commander", asked: false);
            }
        }

#if TESTS
        internal List<string> ScansForSearchForTest;
#endif

        /// <summary>A scan in the list of tasks, beside the one in view. A click on its row shows it.</summary>
        /// <param name="asked">False for one nobody asked for: it says nothing when it is ready or did not work out.</param>
        async Task ScanBehind(RunningScan run, string page, bool asked = true)
        {
            var progress = run.Progress;
            string target = progress.Live.Target, label = Words.Label(target);
            _scansBehind.Add(target, run);
            BackgroundTasks.YieldToUser(target);
            Exception failed = null;
            bool elsewhere = false;
            var turn = ScheduleWork(page, string.Format(Words.Get("Scan {0}"), label), run.Stop.Token, target, reads: target, from: run.Slot);
            run.Slot = null;
            try
            {
                if (!await turn.Ready || run.Stop.IsCancellationRequested || IsClosed) return;
                var row = AddActivity(page, target, open: () => _ = ShowScan("explore", target));
                if (run.Scan != null) row.SpentBefore = run.Clock.ElapsedMilliseconds;
                var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
                void Stop() { progress.KeepFinished = true; run.Stop.Cancel(); Report(); }
                void Report() =>
                    row.Update(string.Format(Words.Get("Scanning {0}"), label), Stop, run.Stop.IsCancellationRequested, progress.Fraction, pause: progress.Pause,
                        done: Views.ToolList.Count(Interlocked.Read(ref progress.Files), "file", "files"), now: ScanProgress.Said(progress.Phase, Words.Get));
                timer.Tick += (s, e) => Report();
                Report();
                RefreshActivityCounts();
                timer.Start();
                try
                {
                    var scanning = run.Start();
                    await Task.WhenAny(scanning, run.Wanted);
                    if (!run.Stop.IsCancellationRequested && (elsewhere = run.Leaves())) return;
                    var tree = await scanning;
                    if (IsClosed || run.Stop.IsCancellationRequested && !progress.KeepFinished) return;
                    progress.Live.ApplyEdits(tree);
                    if (tree.StoppedParts == null) QueueScanHistory(tree, progress.Live);
                    KeepScan(tree, asked);
                }
                finally { timer.Stop(); RemoveActivity(row); }
            }
            catch (OperationCanceledException) { if (asked && !IsClosed) Toast(string.Format(Words.Get("Scan stopped for {0}"), label)); }
            catch (Exception ex) { failed = ex; }
            finally
            {
                _scansBehind.Remove(target);
                if (elsewhere) run.Slot = turn;
                else
                {
                    run.End();
                    progress.Live.Clear();
                    turn.Dispose();
                }
            }
            if (failed != null && asked && !IsClosed) Dialogs.Error(this, string.Format(Words.Get("Could not scan {0}"), label), ScanException.Said(failed.Message, Words.Get));
        }

        /// <summary>What a full scan of a folder reads.  A drive of another PC is read as a whole: the scan that has the folder cannot take in a part.</summary>
        internal static string FullScanReads(string folder) =>
            Views.PlaceFinder.Held(folder) is var (tree, node) && tree != null && node != tree.Root && !ScanEngine.CanRescan(tree, folder) ? tree.Target : folder;

        /// <summary>Reads a folder again with everything in it, for a page that does not show the scan itself: that stays, and so does what the
        /// other pages show.  The scan at hand that has the folder takes it in; where none has it, it gets one of its own.</summary>
        internal async Task FullScanOf(string folder)
        {
            await HoldSaved(folder);
            if (IsClosed) return;
            if (LeftToScan(folder) == null) return;
            var (tree, node) = Views.PlaceFinder.Held(folder);
            bool part = tree != null && node != tree.Root && ScanEngine.CanRescan(tree, folder);
            if (tree != null && tree == AppState.I.Tree || AppState.I.IsScanning && ActiveScan?.For(folder) != null)
            {
                if (part && !AppState.I.IsScanning && !_refreshing) await RescanFolder(tree.GetPath(node));
                else await RescanAsync(full: true, interactive: true, whole: true);
                return;
            }
            if (part)
            {
                await RescanHeld(tree, tree.GetPath(node));
                return;
            }
            string target = LeftToScan(ScanSet.Canonical(tree?.Target ?? folder));
            if (target == null) return;
            var options = Settings.Current.ScanOptionsFor(target);
            options.EarlierSet = tree;
            var run = new RunningScan(options, CreateLiveScan(target));
            await (run.Behind = ScanBehind(run, "commander"));
        }

        /// <summary>As <see cref="RescanFolder"/>, in a scan held beside the one on screen.</summary>
        async Task RescanHeld(FileTree tree, string folder)
        {
            var progress = new ScanProgress { Pause = new WorkPause() };
            string title = string.Format(Words.Get("Full scan of {0}"), folder);
            int version = tree.Version;
            FileTree fresh = null;
            Exception failed = null;
            BackgroundTasks.YieldToUser(folder);
            using (var stop = new CancellationTokenSource())
            using (var turn = ScheduleWork("commander", title, stop.Token, folder, reads: folder))
            {
                if (!await turn.Ready || IsClosed) return;
                var options = Settings.Current.ScanOptionsFor(tree.Target);
                options.HistoryName = "Check saved scan";
                options.PreviousSet = tree;
                options.ChangedPaths = new[] { folder };
                options.Listings = new DirectoryScanner.FolderListings(options.ChangedPaths);
                options.Rescan = folder;
                var row = AddActivity("commander", folder);
                var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
                void Stop() { stop.Cancel(); Report(); }
                void Report() => row.Update(title, Stop, stop.IsCancellationRequested, progress.Fraction, pause: progress.Pause,
                    done: Views.ToolList.Count(Interlocked.Read(ref progress.Files), "file", "files"), now: ScanProgress.Said(progress.Phase, Words.Get));
                timer.Tick += (s, e) => Report();
                Report();
                RefreshActivityCounts();
                timer.Start();
                try
                {
                    fresh = await Task.Run(() => (options.KeepRefreshState ? ScanEngine.Refresh(tree, options, progress, stop.Token, out _) : null) ??
                        ScanEngine.Scan(options, progress, stop.Token));
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { failed = ex; }
                finally { timer.Stop(); RemoveActivity(row); }
            }
            if (IsClosed) return;
            if (failed != null)
            {
                Dialogs.Error(this, string.Format(Words.Get("Could not scan {0}"), folder), ScanException.Said(failed.Message, Words.Get));
                return;
            }
            if (fresh == null)
            {
                Toast(string.Format(Words.Get("Scan stopped for {0}"), folder));
                return;
            }
            var trees = AppState.I.Trees;
            var held = trees.Where(one => one.Value == tree).Select(one => one.Key).ToArray();
            if (held.Length == 0 || tree.Version != version || tree == AppState.I.Tree)
            {
                await FullScanOf(folder);   // (files were changed in it meanwhile, or another page shows it now: once more, with what it knows now)
                return;
            }
            if (fresh != tree)
            {
                QueueScanHistory(fresh, before: tree);
                foreach (string key in held) trees[key] = fresh;
                fresh.TrimWorkingSet();
            }
            fresh.FromCache = false;
            RememberScan(fresh, trackOpen: false);
            TidyUpLater();
            RefreshOverview();
            Toast(string.Format(Words.Get(fresh == tree ? "No changes in {0}, checked in {1}" : "{0} refreshed in {1}"), folder, Format.Duration(Took(fresh))) + MissingNote(fresh),
                kind: fresh.MissingParts.Length > 0 ? NoteKind.Problem : NoteKind.Done);
        }

        /// <summary>A scan that was to be shown goes on in the list of tasks after all.</summary>
        void PutBack(RunningScan run, string page = "home")
        {
            if (run == null || run.Ended) return;
            if (IsClosed || _scansBehind.ContainsKey(run.Progress.Live.Target)) run.Drop();   // (the list has one of the same place)
            else run.Behind = ScanBehind(run, page);
        }

        /// <summary>Results that are ready while something else is in view. Folders on one drive stay scans of their own.</summary>
        void KeepScan(FileTree tree, bool tell = true)
        {
            AppState.I.Forget(tree.Target);   // (a folder that was on screen before is held by its drive's name)
            AppState.I.Trees[tree.Target] = tree;
            RememberScan(tree);
            TidyUpLater();
            if (tree.IsSet) Settings.Current.RememberSet(tree.Target);
            RefreshOverview();
            if (_views.TryGetValue("commander", out var files)) (files as Views.CommanderView)?.Scanned();   // (its folders have their sizes, and its searches what is in it)
            if (tell) Toast(tree.StoppedParts != null ? StoppedNote(tree) : string.Format(Words.Get("Scan ready for {0}"), Words.Label(tree.Target)), Words.Get("Open"), () => OpenKept(tree),
                kind: tree.StoppedParts != null ? NoteKind.Info : NoteKind.Done);
        }

        /// <summary>The results the notice tells of.</summary>
        void OpenKept(FileTree tree)
        {
            if (!AppState.I.Trees.TryGetValue(tree.Target, out var kept) || kept.MissingParts.Length == 0)
            {
                _ = OpenLocations("explore", tree.Target);
                return;
            }
            // (asked for by its name, a group that was stopped would be read again: some of its drives are missing)
            if (AppState.I.Tree != kept) AppState.I.SetTree(kept);
            ShowSavedExplore(kept.Root);
        }
    }
}
