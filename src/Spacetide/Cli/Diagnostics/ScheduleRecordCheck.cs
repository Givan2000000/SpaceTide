using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>
        /// Part of --tray-test, with the window open: the schedule scans one place while several are on screen together.  What
        /// changed in it is on the page Disk changes without a refresh, whether that page is in view or is opened later.
        /// </summary>
        async Task<bool> CheckRecordWhileShown(StringBuilder sb)
        {
            bool ok = true;
            void Check(bool pass, string what)
            {
                sb.AppendLine((pass ? "PASS  " : "FAIL  ") + what);
                ok &= pass;
            }
            void Write(string path, int bytes)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, new byte[bytes]);
            }
            string scratch = AppData.Sub("schedule-record-" + Guid.NewGuid().ToString("N").Substring(0, 8)), a = Path.Combine(scratch, "a"), b = Path.Combine(scratch, "b");
            string set = ScanSet.Canonical(new[] { a, b });
            var (schedule, last) = (Settings.Current.Schedule, Settings.Current.LastScan);
            FileTree Scan(string target) => ScanEngine.Scan(new ScanOptions { Path = target, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
            GrowthView Changes() => GetView<GrowthView>("changes");
            async Task<bool> Lists(params string[] names)
            {
                for (int i = 0; i < 100; i++)
                {
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    if (names.All(name => Changes().ListedForTest.Any(row => row.StartsWith(name, StringComparison.OrdinalIgnoreCase)))) return true;
                    await Task.Delay(50);
                }
                return false;
            }
            string Rows() => Changes().ListedForTest is { Length: > 0 } rows ? string.Join(", ", rows) : "none: " + Changes().StateForTest;
            // as if the drive were on the schedule alone: the scan the schedule keeps up to date is not the one on screen
            async Task RunSchedule(bool due)
            {
                if (_saving != null) await _saving;
                Settings.Current.LastScan = a;
                if (due) await BackgroundTasks.CheckDueForTest();
                else await BackgroundTasks.CheckNowForTest();
            }
            try
            {
                Write(Path.Combine(a, "grows.log"), 20_000);
                Write(Path.Combine(a, "goes.iso"), 300_000);
                Write(Path.Combine(b, "other.bin"), 50_000);
                Settings.Current.Schedule = ScanSchedule.Parse("every 6");
                var shown = await Task.Run(() =>
                {
                    var alone = Scan(a);
                    alone.ScannedAt = DateTime.Now.AddHours(-30);
                    Snapshots.TrySave(alone);
                    ScanCache.Save(alone);
                    var tree = Scan(set);
                    tree.ScannedAt = DateTime.Now.AddHours(-20);
                    Snapshots.TrySave(tree, alone);
                    ScanCache.Save(tree);
                    return tree;
                });
                AppState.I.SetTree(shown);
                ShowView("changes");
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

                Write(Path.Combine(a, "grows.log"), 90_000);
                Write(Path.Combine(a, "added.jpg"), 28_000);
                File.Delete(Path.Combine(a, "goes.iso"));
                Write(Path.Combine(b, "unseen.bin"), 70_000);   // (not on the schedule)
                await RunSchedule(due: true);
                bool listed = await Lists("grows.log", "added.jpg", "goes.iso");
                Check(listed && _current == "changes" && AppState.I.Tree?.Target == set && Changes().EarlierPointsForTest.Count == 1 && !Rows().Contains("unseen.bin"),
                    "a scheduled scan of one place, with Disk changes open on two: its files are listed at once (" + Rows() + ")");

                ShowView("explore");
                Write(Path.Combine(a, "later.zip"), 45_000);
                await RunSchedule(due: false);
                Check(AppState.I.Tree.FindByPath(Path.Combine(a, "later.zip")) < 0, "... with another page open, what is on screen stays as it is");
                ShowView("changes");
                listed = await Lists("later.zip");
                Check(listed && Changes().EarlierPointsForTest.Count == 2, "... and Disk changes has it as soon as it is opened (" + Rows() + ")");
                if (_saving != null) await _saving;
                var saved = ScanCache.LoadComplete(set, SizeMetric.OnDisk, 30);
                Check(saved?.FindByPath(Path.Combine(a, "later.zip")) >= 0 && saved.HistoryTime(a) > saved.HistoryTime(b), "... also after the next start");
            }
            finally
            {
                if (_saving != null) await _saving;
                (Settings.Current.Schedule, Settings.Current.LastScan) = (schedule, last);
                foreach (string target in new[] { a, b, set })
                {
                    if (ScanCache.Find(target) is { } info) File.Delete(info.File);
                    Snapshots.Delete(Snapshots.List(target));
                }
                Directory.Delete(scratch, recursive: true);
                BackgroundTasks.Apply();
            }
            return ok;
        }
    }
}
