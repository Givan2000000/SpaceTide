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

        internal async void ScanOverview(string target)
        {
            if (!string.IsNullOrEmpty(target)) await StartRequestedScan(target, resultView: "home");
        }

        // Another scan started from Overview leaves the first one in view.
        async Task StartRequestedScan(string path, ScanMethod method = ScanMethod.Auto, string folder = null, string selection = null, string resultView = null)
        {
            string target = ScanSet.Canonical(path);
            if (resultView != "home" && string.Equals(ActiveScan?.Target, target, StringComparison.OrdinalIgnoreCase) && _scanCts != null)
            {
                BrowseScan_Click(this, null);
                return;
            }
            if (_scansBehind.ContainsKey(target) || _slots.Any(s => s.Resource == WorkResource.LiveBrowser &&
                string.Equals(s.Key, target, StringComparison.OrdinalIgnoreCase)))
            {
                Toast(Words.Get("This scan is already in the activity list"));
                return;
            }
            if (!_slots.Any(s => s.Resource == WorkResource.LiveBrowser))
            {
                if (resultView == "home" && string.Equals(AppState.I.Tree?.Target, target, StringComparison.OrdinalIgnoreCase))
                    await RescanAsync(interactive: true);
                else
                    await StartScanAsync(path, method, folder, selection, resultView: resultView);
                return;
            }
            var options = Settings.Current.ScanOptionsFor(target, method == ScanMethod.Auto ? (ScanMethod?)null : method);
            options.UseSavedDriveIndex = method == ScanMethod.Auto && Settings.Current.ReopenLastScan;
            if (AppState.I.Trees.TryGetValue(target, out var earlier)) options.EarlierSet = earlier;
            var run = new RunningScan(options, CreateLiveScan(target));
            await (run.Behind = ScanBehind(run, "home"));
        }

        /// <summary>A scan in the list of tasks, beside the one in view. A click on its row shows it.</summary>
        async Task ScanBehind(RunningScan run, string page)
        {
            var progress = run.Progress;
            string target = progress.Live.Target, label = Words.Label(target);
            _scansBehind.Add(target, run);
            Exception failed = null;
            bool elsewhere = false;
            using (var turn = ScheduleWork(page, string.Format(Words.Get("Scan {0}"), label), run.Stop.Token, target))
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
                        KeepScan(tree);
                    }
                    finally { timer.Stop(); RemoveActivity(row); }
                }
                catch (OperationCanceledException) { if (!IsClosed) Toast(string.Format(Words.Get("Scan stopped for {0}"), label)); }
                catch (Exception ex) { failed = ex; }
                finally
                {
                    _scansBehind.Remove(target);
                    if (!elsewhere)
                    {
                        run.End();
                        progress.Live.Clear();
                    }
                }
            if (failed != null && !IsClosed) Dialogs.Error(this, string.Format(Words.Get("Could not scan {0}"), label), ScanException.Said(failed.Message, Words.Get));
        }

        /// <summary>A scan that was to be shown goes on in the list of tasks after all.</summary>
        void PutBack(RunningScan run, string page = "home")
        {
            if (run == null || run.Ended) return;
            if (IsClosed || _scansBehind.ContainsKey(run.Progress.Live.Target)) run.Drop();   // (the list has one of the same place)
            else run.Behind = ScanBehind(run, page);
        }

        /// <summary>Results that are ready while something else is in view. Folders on one drive stay scans of their own.</summary>
        void KeepScan(FileTree tree)
        {
            AppState.I.Trees[tree.Target] = tree;
            RememberScan(tree);
            TidyUpLater();
            if (tree.IsSet) Settings.Current.RememberSet(tree.Target);
            RefreshOverview();
            Toast(tree.StoppedParts != null ? StoppedNote(tree) : string.Format(Words.Get("Scan ready for {0}"), Words.Label(tree.Target)), Words.Get("Open"), () => OpenKept(tree),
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
