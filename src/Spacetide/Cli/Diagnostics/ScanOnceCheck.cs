#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--action scan-once-check: folders stand for drives.  While one of them is scanned, everything that can scan is asked to:
        /// what is being scanned must be left alone, and the rest be read once.</summary>
        async Task<bool> CheckScannedOnce(string output)
        {
            var report = new StringBuilder();
            bool passed = true;
            void Check(bool ok, string what)
            {
                passed &= ok;
                report.AppendLine((ok ? "PASS  " : "FAIL  ") + what);
            }
            string scratch = Directory.CreateDirectory(output + ".once").FullName;
            var drives = "QRS".Select(letter => ScanSet.Canonical(Directory.CreateDirectory(Path.Combine(scratch, "drive " + letter)).FullName)).ToArray();
            string all = ScanSet.Canonical(drives), inner = Path.Combine(drives[1], "inner");
            foreach (string drive in drives)
            {
                Directory.CreateDirectory(Path.Combine(drive, "inner"));
                File.WriteAllText(Path.Combine(drive, "one.txt"), "one");
                File.WriteAllText(Path.Combine(drive, "inner", "two.txt"), "one");
            }
            var reads = new int[3];
            string Reads()
            {
                string now = string.Join(" ", reads);
                Array.Clear(reads, 0, reads.Length);
                return now;
            }
            async Task<bool> Until(Func<bool> done)
            {
                for (int i = 0; i < 400 && !done(); i++) await Task.Delay(20);
                return done();
            }
            bool Idle() => !IsBusy && _scanCts == null && _scansBehind.Count == 0 && _slots.Count == 0;
            async Task<RunningScan> Held(string path)
            {
                var run = new RunningScan(Settings.Current.ScanOptionsFor(path, ScanMethod.Enumerate), CreateLiveScan(path));
                run.Progress.Pause.Set(true);
                run.Behind = ScanBehind(run, "home");
                await Until(() => run.Scan != null);
                await Task.Delay(100);
                Reads();
                return run;
            }
            async Task Ends(RunningScan run)
            {
                run.Progress.Pause.Set(false);
                await Until(Idle);
                await Task.Delay(50);
                Reads();
            }
            bool Said(string words, params string[] places) => ToastSaid == string.Format(Words.Get(words), PlaceNames(places));
            HomeView home = null;
            ButtonBase Button(string name) => Descendants<Button>(home).FirstOrDefault(b => b.IsVisible && Equals(b.Content, name));
            void Click(ButtonBase button) { if (button?.IsEnabled == true) button.RaiseEvent(new System.Windows.RoutedEventArgs(ButtonBase.ClickEvent)); }
            async Task Overview()
            {
                ShowView("home");
                home = GetView<HomeView>("home");
                await Until(() => home.LocalTarget == all);
                await Task.Delay(100);
                UpdateLayout();
            }
            var made = HomeView.FakeDrives;
            bool journal = Settings.Current.JournalRefresh;
            var state = AppState.I;
            try
            {
                Settings.Current.JournalRefresh = false;   // (each read is counted)
                ScanEngine.DriveForTests = path => path + "\\";
                ScanEngine.StartedForTests = path => { int i = Array.IndexOf(drives, path); if (i >= 0) Interlocked.Increment(ref reads[i]); };
                HomeView.FakeDrives = drives.Select((path, i) => new VolumeInfo { Root = path, Letter = "QRS"[i], Kind = DriveKind.Fixed, IsReady = true,
                    TotalBytes = 1L << 30, FreeBytes = 1L << 29 }).ToList();
                await Overview();

                // nothing scanned yet, one drive at it
                var run = await Held(drives[1]);
                await Overview();
                Check(Button("Scan R:")?.IsEnabled == false && Button("Scan Q:")?.IsEnabled == true && home.ScanAll.IsEnabled, "Overview: the button of the drive that is scanned is off, the others are not");
                int scans = RunningScan.StartedForTests.Count;
                ScanOverview(drives[1]);
                Check(RunningScan.StartedForTests.Count == scans && Said("Already being scanned: {0}.", drives[1]), "asked for all the same, it is not scanned again: " + ToastSaid);
                Click(home.ScanAll);
                Check(Said("Already being scanned: {0}. The others are scanned now.", drives[1]), "Scan This PC says what it leaves out: " + ToastSaid);
                Check(await Until(() => reads[0] == 1 && reads[2] == 1 && !state.IsScanning), "it scans the others");
                Check(Reads() == "1 0 1" && !run.Scan.IsCompleted, "each once, and the busy one not at all");
                await Ends(run);
                await Overview();
                Check(home.ScanAll.IsEnabled && Descendants<Button>(home).Where(b => b.IsVisible && Equals(b.Content, "Scan again")).All(b => b.IsEnabled), "done: all buttons are on again");

                // a scan of all of them at hand, one drive at it again
                await StartScanAsync(all, forceFull: true, resultView: "home");
                await Until(Idle);
                Reads();
                File.WriteAllText(Path.Combine(drives[0], "new.txt"), "new");
                run = await Held(drives[1]);
                await Overview();
                RefreshScan(full: false);
                Check(await Until(() => reads[0] == 1 && reads[2] == 1 && !IsBusy) && Reads() == "1 0 1", "Refresh reads the drives that are not being scanned, and only those");
                var tree = state.Tree;
                Check(tree.Target == all && tree.MissingParts.Length == 0 && tree.Files[tree.Root] == 7 && tree.FindByPath(Path.Combine(inner, "two.txt")) >= 0 && tree.CheckStructure() == "",
                    $"the results have the new file, and the busy drive as it was: {tree.Files[tree.Root]} files {tree.CheckStructure()}");
                await Overview();
                RefreshScan(full: true);
                Check(await Until(() => reads[0] == 1 && reads[2] == 1 && !IsBusy) && Reads() == "1 0 1" && state.Tree != tree && state.Tree.Files[state.Tree.Root] == 7, "Full scan too");
                ShowView("explore");
                state.OpenExploreLocation(state.Tree.FindByPath(drives[1]));
                Rescan();
                Check(Said("Already being scanned: {0}.", drives[1]) && !IsBusy && Reads() == "0 0 0", "Refresh in Disk usage, in the busy drive: nothing is read");
                state.OpenExploreLocation(state.Tree.Root);
                Rescan();
                Check(await Until(() => reads[0] == 1 && reads[2] == 1 && !IsBusy) && Reads() == "1 0 1", "in all of them: only the others");
                scans = RunningScan.StartedForTests.Count;
                await FullScanOf(inner);
                Check(RunningScan.StartedForTests.Count == scans && !IsBusy && Said("Already being scanned: {0}.", inner), "Full scan of a folder on it, from File manager: not beside it");
                ScanForSearch(new[] { drives[1] });
                Check(!await CheckQuietly(scheduled: true) && RunningScan.StartedForTests.Count == scans && Reads() == "0 0 0", "a scheduled check waits for another time");
                await Ends(run);

                // one that ended before it had them all
                Directory.Move(drives[1], drives[1] + " away");
                await StartScanAsync(all, forceFull: true, resultView: "home");
                await Until(Idle);
                Directory.Move(drives[1] + " away", drives[1]);
                bool lacks = state.Tree.MissingParts.SequenceEqual(new[] { drives[1] });
                ScanCache.Save(state.Tree);
                state.SetTree(null);
                state.Trees.Clear();
                state.Trees[all] = ScanCache.LoadComplete(all, Settings.Current.LogicalSize ? SizeMetric.Logical : SizeMetric.OnDisk, Settings.Current.RecentDays, lacking: true);
                Reads();
                await FinishScan(all);
                Check(lacks && await Until(Idle) && Reads() == "0 1 0" && state.Tree.MissingParts.Length == 0 && state.Tree.Files[state.Tree.Root] == 7 && state.Tree.CheckStructure() == "",
                    "Finish the scan, of a group that was saved and opened again: only the drive that was missing is read, and the others still are there");

                // all of them at it
                run = await Held(all);
                await Overview();
                Check(!home.ScanAll.IsEnabled && !Descendants<Button>(home).Any(b => b.IsVisible && b.IsEnabled && b.Content is string name && name.StartsWith("Scan ")), "all being scanned: no button to scan");
                scans = RunningScan.StartedForTests.Count;
                RefreshScan(full: false);
                await Task.Delay(200);
                Check(!IsBusy && Said("Already being scanned: {0}.", drives) && Reads() == "0 0 0", "Refresh reads nothing");
                state.SetTree(null);
                state.Trees.Clear();
                var shown = OpenLocations("explore", drives[1]);
                Check(await Until(() => _shownScan == run && state.Tree?.LiveSession != null) && RunningScan.StartedForTests.Count == scans, "a drive of it, opened in Disk usage: the scan at work is shown");
                run.Progress.Pause.Set(false);
                await shown;
                Check(await Until(Idle) && Reads() == "0 0 0" && state.Tree.Target == all && state.Tree.Files[state.Tree.Root] == 7, "and ends as one");

                // what cannot leave it out waits for it
                state.SetTree(null);
                state.Trees.Clear();
                run = await Held(drives[1]);
                shown = OpenLocations("explore", ScanSet.Canonical(drives.Skip(1)));
                Check(await Until(() => _slots.Any(slot => slot.Waiting)) && Reads() == "0 0 0", "two drives together in Disk usage, one of them busy: it waits its turn: " + ToastSaid);
                run.Progress.Pause.Set(false);
                await shown;
                Check(await Until(Idle) && state.Tree.Files[state.Tree.Root] == 4, "then both are there");
                Reads();
                state.SetTree(null);
                state.Trees.Clear();
                run = await Held(drives[1]);
                scans = RunningScan.StartedForTests.Count;
                var dupes = GetView<DuplicatesView>("dupes");
                dupes.SetLocations(drives[1]);
                var search = dupes.RunSearchForTest();
                await Task.Delay(500);
                bool waits = !search.IsCompleted && state.Trees.Count == 0;
                run.Progress.Pause.Set(false);
                await search;
                Check(waits && await Until(Idle) && state.Trees.Count == 1 && RunningScan.StartedForTests.Count == scans, "Duplicates waits for the scan of its drive, and uses it");

                // a scan that goes from the list of tasks to a page and back has its drive all the time
                state.SetTree(null);
                state.Trees.Clear();
                run = await Held(drives[1]);
                using (var later = ScheduleWork("home", "Check", operation: "waits", reads: drives[1]))
                {
                    bool first = later.Waiting;
                    shown = OpenLocations("explore", drives[1]);
                    bool onPage = await Until(() => _shownScan == run && state.Tree?.LiveSession != null) && later.Waiting;
                    var away = OpenLocations("explore", drives[0]);
                    bool back = await Until(() => _scansBehind.Values.Contains(run) && _shownScan != run) && later.Waiting;
                    await Task.Delay(200);
                    back &= later.Waiting;
                    run.Progress.Pause.Set(false);
                    bool turn = await Until(() => !later.Waiting);
                    Check(first && onPage && back && turn, $"what waits for a drive waits until its scan has ended, also while that is shown and put back (waits {first}, {onPage}, {back}; then its turn {turn})");
                    await shown;
                    await away;
                }
                Check(await Until(Idle), "nothing is left in the queue after it");
                Reads();
                state.SetTree(null);
                state.Trees.Clear();
                await OpenLocations("explore", drives[1]);
                await Until(Idle);
                ShowView("dupes");
                state.SetTree(null);

                // a scan held beside the one on screen, as Files has them, takes in what changed
                Settings.Current.JournalRefresh = true;
                FileTree Beside() => state.Trees.Values.Single();
                bool Has(string name) => Beside().FindByPath(Path.Combine(drives[1], name)) >= 0;
                File.WriteAllText(Path.Combine(drives[1], "later.txt"), "later");
                await UpdateIfQuick(Beside());
                Check(state.Tree != Beside() && Has("later.txt"), "a scan held for Files takes in what changed");
                run = await Held(drives[1]);
                File.WriteAllText(Path.Combine(drives[1], "last.txt"), "last");
                Toast("-");
                await UpdateIfQuick(Beside());
                Check(!Has("last.txt") && ToastSaid == "-", "not while its drive is being scanned, and without a word");
                await UpdateScan(Beside());
                Check(!Has("last.txt") && Said("Already being scanned: {0}.", drives[1]), "asked for by hand: it is said");
                await Ends(run);
                await UpdateScan(Beside());
                Check(Has("last.txt"), "done: it takes them in again");
                Check(ReadTwiceForTest.Count == 0, "no place was read twice at once " + string.Join(", ", ReadTwiceForTest.Distinct()));
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                foreach (var run in _scansBehind.Values.ToArray()) run.Progress.Pause.Set(false);
                await Until(Idle);
                HomeView.FakeDrives = made;
                Settings.Current.JournalRefresh = journal;
                ScanEngine.StartedForTests = null;
                ScanEngine.DriveForTests = null;
                try { Directory.Delete(scratch, true); } catch (IOException) { }
            }
            report.AppendLine(passed ? "ONCE PASSED" : "ONCE FAILED");
            File.WriteAllText(output + ".once.txt", report.ToString());
            return passed;
        }
    }
}
#endif
