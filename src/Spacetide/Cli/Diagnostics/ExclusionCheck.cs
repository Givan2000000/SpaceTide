using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Views
{
    public partial class RenameView
    {
        internal IEnumerable<string> ListedForTest => Enumerable.Range(0, _list.Count).Select(_list.PathOf);
    }
}

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // --view home --action exclusions-check. A folder put on the ignore list leaves every page at once, the one on screen and
        // those opened after it, with its sizes and counts; taken off the list again it is back where a scan is shown.
        async Task<bool> CheckExclusions(string image)
        {
            string report = image + ".exclusions.txt";
            int failed = 0;
            void Check(bool ok, string message)
            {
                File.AppendAllText(report, (ok ? "PASS " : "FAIL ") + message + Environment.NewLine);
                if (!ok) failed++;
            }
            string folder = Path.Combine(Path.GetTempPath(), "exclusions-" + Guid.NewGuid().ToString("N"));
            string skip = Path.Combine(folder, "skip"), one = Path.Combine(folder, "single.mp3");
            const int mb = 1 << 20;
            void Put(string name, int size, byte content)
            {
                string path = Path.Combine(folder, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var bytes = new byte[size];
                for (int i = 0; i < size; i += 512) bytes[i] = content;
                File.WriteAllBytes(path, bytes);
            }
            FileTree Read(DateTime at)
            {
                var tree = ScanEngine.Scan(new ScanOptions { Path = folder, Method = ScanMethod.Enumerate }, new ScanProgress(), CancellationToken.None);
                tree.ScannedAt = at;
                Snapshots.Save(tree);
                return tree;
            }
            bool Out(string path) => path != null && (ScanSet.Contains(skip, path) || string.Equals(path, one, StringComparison.OrdinalIgnoreCase));
            // Every row of every list of the page, by the path or the entry of the scan that it stands for.
            (int Out, int Kept) Rows()
            {
                if (ViewHost.Content is RenameView names) return (names.ListedForTest.Count(Out), names.ListedForTest.Count(path => !Out(path)));
                int left = 0, kept = 0;
                foreach (var list in Descendants<ItemsControl>((DependencyObject)ViewHost.Content).Where(l => l is ListView or ListBox))
                    foreach (object row in list.Items.Cast<object>().Take(500))
                    {
                        string path = row.GetType().GetProperty("Path")?.GetValue(row) as string;
                        if (path == null && row is TreeRow { Node: >= 0 } entry) path = AppState.I.Tree.GetPath(entry.Node);
                        if (path == null || !ScanSet.Contains(folder, path)) continue;
                        if (Out(path)) left++;
                        else kept++;
                    }
                return (left, kept);
            }
            var before = Settings.Current.Exclusions;
            var ignored = new[] { skip, one };
            async Task Settled()
            {
                for (int i = 0; i < 6; i++)
                {
                    await Task.Delay(60);
                    await WaitForPage(() => !HasActiveWork, seconds: 5);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                }
            }
            try
            {
                Put(@"keep\a.bin", 3 * mb, 1);
                Put(@"skip\b.bin", 3 * mb, 1);
                Put(@"skip\deep\c.bin", 3 * mb, 1);
                Put("d.bin", 3 * mb, 1);
                Read(DateTime.Now.AddHours(-2));
                Put(@"skip\deep\film.mp4", 24 * mb, 2);
                Put("single.mp3", 5 * mb, 3);
                Put(@"keep\more.bin", 2 * mb, 4);
                var tree = Read(DateTime.Now);
                AppState.I.SetTree(tree);

                var dupes = GetView<DuplicatesView>("dupes");
                var rename = GetView<RenameView>("rename");
                var pages = new (string Page, Func<Task> Fill, bool ComesBack)[]
                {
                    ("explore", () => { ((ListBox)GetView<ExploreView>("explore").TreeList).UpdateLayout(); return Task.CompletedTask; }, true),
                    ("search", () => { SearchFor("*.bin | *.mp?"); return Task.CompletedTask; }, true),
                    ("files", () => Task.CompletedTask, true),
                    ("changes", () => Task.CompletedTask, true),
                    ("dupes", async () => { dupes.SetLocations(folder); dupes.SkipSystem.IsChecked = false; await dupes.RunSearchForTest(); }, false),
                    ("rename", () => { rename.AddPaths(new[] { skip, one, Path.Combine(folder, "keep"), Path.Combine(folder, "d.bin") }); return WaitForPage(() => rename.PreviewIdle, 5); }, false),
                    ("copy", () => GetView<CopyView>("copy").AddPaths(new[] { skip, one, Path.Combine(folder, "keep") }), false),
                    ("delete", () => GetView<DeleteFilesView>("delete").AddPaths(new[] { skip, one, Path.Combine(folder, "keep") }), false),
                };
                foreach (var (page, fill, back) in pages)
                {
                    ShowView(page);
                    await fill();
                    await Settled();
                    var had = Rows();
                    Check(had.Out > 0 && had.Kept > 0, $"{page}: lists what is in the folder to ignore and what is not ({had.Out}, {had.Kept})");
                    Ignore(ignored);
                    await Settled();
                    var has = Rows();
                    Check(has.Out == 0 && has.Kept > 0, $"{page}: ignored paths leave the page on screen, the others stay ({has.Out}, {has.Kept})");
                    SetExclusions(before);
                    await Settled();
                    if (back) Check(Rows() == had, $"{page}: taken off the list they are back ({Rows()})");
                }

                // ignored on another page, and opened after that
                ShowView("about");
                Ignore(ignored);
                foreach (string page in new[] { "explore", "search", "files", "changes" })
                {
                    ShowView(page);
                    await Settled();
                    var has = Rows();
                    Check(has.Out == 0 && has.Kept > 0, $"{page}: opened later it leaves them out too ({has.Out}, {has.Kept})");
                }
                var shown = AppState.I.Tree;
                long size = shown.Size[shown.Root];
                Check(shown.Files[shown.Root] == 3 && size == 8L * mb, $"the scan counts and adds up what is left ({shown.Files[shown.Root]} files, {size / mb} MB)");
                ShowView("types");
                await Settled();
                var kinds = ((ListView)((FrameworkElement)ViewHost.Content).FindName("List")).Items.Cast<TypeRow>().ToList();
                Check(kinds.Count > 0 && kinds.Where(k => k.Sum.Whole && k.Sum.More == 0).Sum(k => k.Sum.Files) == 3, $"types: the kinds of files are those of what is left ({string.Join(", ", kinds.Select(k => k.Name + " " + k.Sum.Files))})");

                // the tools take neither, whatever way they are given them
                foreach (var (page, add) in new (string, Func<Task>)[]
                {
                    ("copy", () => GetView<CopyView>("copy").AddPaths(new[] { skip, one, Path.Combine(skip, "b.bin") })),
                    ("delete", () => GetView<DeleteFilesView>("delete").AddPaths(new[] { skip, one, Path.Combine(skip, "b.bin"), folder })),
                    ("rename", () => { rename.AddPaths(new[] { skip, one, Path.Combine(skip, "b.bin") }); return WaitForPage(() => rename.PreviewIdle, 5); }),
                })
                {
                    ShowView(page);
                    await add();
                    await Settled();
                    Check(Rows().Out == 0, page + ": ignored items added by hand are not taken");
                }
                ShowView("dupes");
                await dupes.RunSearchForTest();
                await Settled();
                Check(Rows() is { Out: 0, Kept: 2 }, $"dupes: a new search compares only what is left ({Rows()})");
                await Capture(image + ".dupes.png");
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                SetExclusions(before);
                Snapshots.DeleteDrive(folder);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
            File.AppendAllText(report, failed == 0 ? "EXCLUSIONS PASSED" : "EXCLUSIONS FAILED");
            return failed == 0;
        }
    }
}
