using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using Spacetide.Core.Rename;

namespace Spacetide.UI.Views
{
    internal sealed partial class FindFilesDialog
    {
        internal static void CheckMixedPicks()
        {
            var window = new Window();
            try
            {
                var picker = new FindFilesDialog(window, null, ListedPaths.None, "Rename", true, false, Array.Empty<(string, bool)>(), FolderUse.Files);
                string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
                string folder = Path.Combine(root, "Album"), nested = Path.Combine(folder, "Sub", "First.jpg");
                var siblings = Enumerable.Range(0, 150).Select(i => Path.Combine(root, i.ToString())).ToArray();
                var paths = siblings.Select(path => (path, true)).ToList();
                paths.AddRange(Enumerable.Range(0, 200).Select(i => (Path.Combine(folder, i + ".jpg"), false)));
                paths.Add((nested, false));
                paths.Add((folder, true));   // takes the direct children already picked
                paths.Add((Path.Combine(folder, "0.jpg"), false));   // already covered
                paths.Add((nested, false));   // the last copy decides its place
                picker.PutPaths(paths);
                var expected = siblings.Concat(new[] { folder, nested }).ToArray();
                if (picker._byPath.Count != expected.Length || !picker._entries.Select(e => e.Path).SequenceEqual(expected) ||
                    picker._entries.Any(e => picker._byPath[e.Path] != e))
                    throw new InvalidOperationException("Mixed picks lost a folder, changed order or repeated a file.");

                Controls.LazyRows<Row> Rows(int count, int offset) => new Controls.LazyRows<Row>(count,
                    i => picker.NewRow(new PlaceFinder.Found { Path = Path.Combine(root, "file" + (i + offset)) }, i), row => row.Place);
                picker.SetRows(Rows(8, 0));
                picker.Files.SelectedIndex = 2;
                picker.Files.Pick(1, 4);
                picker.SetRows(Rows(12, 0), grown: true);
                if (picker.Files.SelectedIndex != 2 || !picker.Files.PickedPlaces().SequenceEqual(Enumerable.Range(1, 4)))
                    throw new InvalidOperationException("More results changed the picker's selection.");
                var old = picker._rows[2];
                picker.SetRows(Rows(8, 20));
                picker.Files.Pick(1, 4);
                old.Box = true;
                if (!picker._entries.Select(e => e.Path).SequenceEqual(expected))
                    throw new InvalidOperationException("A click from a previous list marked other files.");
            }
            finally { window.Close(); }
        }

        void Tick(string folder, bool on = true)
        {
            if (on) Put(EntryFor(NewRow(new PlaceFinder.Found { Path = folder, Folder = true, Drive = Core.ScanSet.IsDriveRoot(folder) }, 0)));
            else Remove(folder);
            BasketChanged();
        }

        async Task Counted()
        {
            do await Task.Delay(5);
            while (_counting != null);
        }

        /// <summary>Folders and drives ticked in a list that was read from the disk are counted from the scan that has them, and what is
        /// being listed for one goes on when another is ticked or taken out.</summary>
        /// <param name="held">Takes the scan that has <paramref name="wide"/> away, and gives it back.</param>
        internal static async Task CheckCounting(string wide, int folders, int scanned, int files, string other, Action<bool> held, Action<bool, string> check)
        {
            var window = new Window();
            var picker = new FindFilesDialog(window, null, ListedPaths.None, "Rename", true, false, Array.Empty<(string, bool)>(), FolderUse.Files | FolderUse.Deep);
            try
            {
                int before = FolderListing.Listed;
                picker.Tick(wide);
                await picker.Counted();
                check(picker._tally.Known == scanned && picker._tally.FromScan && FolderListing.Listed == before,
                    $"a folder ticked in a list from the disk is counted from the open scan that has it ({picker._tally.Known:N0} files, {FolderListing.Listed - before:N0} folders read)");
                picker.Tick(wide, on: false);
                held(false);
                before = FolderListing.Listed;
                picker.Tick(wide);
                const int changes = 20;
                for (int i = 0; i < changes; i++)
                {
                    await Task.Delay(1);
                    picker.Tick(other);
                    await Task.Delay(1);
                    picker.Tick(other, on: false);
                }
                await picker.Counted();
                int read = FolderListing.Listed - before, once = folders + 1, others = changes * 2;
                check(picker._tally.Known == files && read >= once && read <= once + others,
                    $"what is read for one folder goes on while another is ticked and taken out ({picker._tally.Known:N0} files, {read:N0} folders read, {once:N0} there)");
                held(true);
                check(!picker.FindAgain(unknown: true), "and what was read stays when a scan of it is opened");
            }
            finally
            {
                held(true);
                window.Close();
            }
        }

        /// <summary>--view rename --action count-drives: ticks every drive of the open or the newest saved scan in This PC, takes one out and puts it back, and says
        /// how long each count took, and then how long Add takes for each.</summary>
        internal static async Task TimeCounting(Action<string> say)
        {
            var window = new Window();
            var picker = new FindFilesDialog(window, null, ListedPaths.None, "Rename", true, false, Array.Empty<(string, bool)>(), FolderUse.Files | FolderUse.Deep);
            try
            {
                var opening = Stopwatch.StartNew();
                var tree = AppState.I.Tree ?? await Task.Run(() => Core.ScanCache.Load(Core.ScanCache.List().First().File, Settings.Current.RecentDays));
                AppState.I.Trees[tree.Target] = tree;
                say($"Saved scan opened: {opening.ElapsedMilliseconds:N0} ms, {tree.Count:N0} entries");
                var drives = Core.ScanSet.Parts(tree.Target).ToArray();
                async Task Time(string what, Action change)
                {
                    int listed = FolderListing.Listed;
                    var clock = Stopwatch.StartNew();
                    change();
                    long window = clock.ElapsedMilliseconds;
                    await picker.Counted();
                    say($"{what}: {clock.ElapsedMilliseconds:N0} ms ({window:N0} in the window), {picker._tally.Known:N0} files, {FolderListing.Listed - listed:N0} folders read, from the scan {picker._tally.FromScan}");
                }
                foreach (string drive in drives) await Time("Tick " + drive, () => picker.Tick(drive));
                foreach (string drive in drives)
                {
                    await Time("Take out " + drive, () => picker.Tick(drive, on: false));
                    await Time("Tick it again", () => picker.Tick(drive));
                }
                // what Add does then: each brought up to date from the drive
                foreach (var entry in picker._entries.ToArray())
                {
                    int listed = FolderListing.Listed;
                    var clock = Stopwatch.StartNew();
                    using var most = new CancellationTokenSource(20_000);
                    try
                    {
                        var tally = await Task.Run(() => picker.Count(new[] { entry }, picker._rule, new string[0], most.Token, exact: true));
                        say($"Add {entry.Path}: {clock.ElapsedMilliseconds:N0} ms, {tally.Known:N0} files, {FolderListing.Listed - listed:N0} folders read");
                    }
                    catch (OperationCanceledException) { say($"Add {entry.Path}: ended after {clock.ElapsedMilliseconds:N0} ms, {FolderListing.Listed - listed:N0} folders read"); }
                }
            }
            finally { window.Close(); }
        }
    }

    public partial class RenameView
    {
        // --view rename --action scale-check. Start at the picker's handoff. All entries are
        // synthetic, so every name is eligible for the rules without creating files on disk.
        async Task CheckLargePreview()
        {
            FindFilesDialog.CheckMixedPicks();
            const int folders = 2000, each = 1000, total = folders * each;
            var input = await Task.Run(() =>
            {
                var added = new FindFilesDialog.AddResult { UsesContents = true, Held = total };
                string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
                // (added as one folder: the row with its heading is higher than the others)
                added.Chosen.Add(new AddedFolder(root, FolderUse.Files | FolderUse.Deep));
                for (int i = 0; i < folders; i++)
                {
                    var read = new FolderRead { Path = Path.Combine(root, i.ToString()), Entries = new List<FolderEntry>(each) };
                    for (int j = 0; j < each; j++)
                        read.Entries.Add(new FolderEntry { Name = $"IMG_{j:D4}.jpg", Modified = i * each + j + 1 });
                    added.Known.Add(read);
                    added.Parts.Add(new FolderPicks { Read = read, AllFiles = true });
                }
                return added;
            });
            var clock = Stopwatch.StartNew();
            async Task WaitForPreview(string action)
            {
                while (!PreviewIdle && clock.Elapsed.TotalSeconds < 90) await Task.Delay(10);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (!PreviewIdle) throw new TimeoutException(action);
            }

            async Task Settled(string action)
            {
                await WaitForPreview(action);
                RenderReport.Add($"{action} {clock.ElapsedMilliseconds} ms, {_list.Count} rows, {_shown?.Ready} ready");
                clock.Restart();
            }

            Take(input);
            await Settled("Import");
            if (_list.Count != total || _shown?.Unchanged != total || List.Items.Count != total)
                throw new InvalidOperationException("Incomplete picker import or list.");
            Rules.Add(new Rule(RuleKind.Add) { Text = "Trip " });
            Rules.Add(new Rule(RuleKind.Number));
            BuildRules();
            RulesChanged();
            await Settled("Add text and number");
            // the rows of a list this long are made when they are seen: at its end, and picked with everything between
            List.ScrollIntoView(_rows[total - 1]);
            await Settled("Go to the end");
            if (Made() > 400) throw new InvalidOperationException($"{Made()} rows made for one screen.");
            List.Pick(0, total - 1);
            await Settled("Pick every row");
            if (List.PickedCount != total || Made() > 800) throw new InvalidOperationException("Picking the list made its rows.");
            RightClickLetters();
            List.Pick(0, 0);
            await Settled("Menu of every row");
            var box = FirstBox(EditorFields);
            foreach (string text in new[] { "S", "Su", "Sum", "Summ", "Summe", "Summer " })
            {
                box.Text = text;
                if (RenameBtn.IsEnabled) throw new InvalidOperationException("An outdated plan was actionable.");
                await Task.Delay(35);
            }
            await Settled("Rapid edits");
            if (_shown?.Ready != total || !RenameBtn.IsEnabled || !_shown.NewName[0].StartsWith("Summer ") ||
                !_shown.NewName[total - 1].StartsWith("Summer ")) throw new InvalidOperationException("Stale rule result.");
            if (RenameBtn.TranslatePoint(new Point(0, RenameBtn.ActualHeight), Page).Y > Page.ActualHeight + 1)
                throw new InvalidOperationException("The Rename button is below the preview.");
            CheckReview(total, 0, each - 1, each, total - 1);
            // These two folders both have an IMG_0001. Reversing the name column
            // must keep their relative order, including in a filtered view.
            var byName = Order(_list, _shown, "name", true, new[] { 0, 1, each + 1, 2 });
            if (!byName.SequenceEqual(new[] { 2, 1, each + 1, 0 })) throw new InvalidOperationException("Equal names changed places.");
            var crossed = Order(_list, _shown, "name", true, new[] { 0, each + 1, 1, 2 });
            if (!crossed.SequenceEqual(byName)) throw new InvalidOperationException("Out-of-order ties survived the sort.");
            clock.Restart();
            NameFilter.Text = "IMG_0001";
            if (_filtering && Picked().Any()) throw new InvalidOperationException("A pending filter exposed a stale selection.");
            await Settled("Filter");
            if (_shown?.Ready != folders || MatchCount != folders) throw new InvalidOperationException("Incorrect filtered plan.");
            CheckReview(folders, 0, folders / 2, folders - 1);
            clock.Restart();
            NameFilter.Clear();
            await Settled("Reset filter");
            SortBy("changed", true);
            await Settled("Sort");
            if (_list.Modified[0] != total || _shown?.Ready != total) throw new InvalidOperationException("Sort failed.");
            NameFilter.Text = "IMG_0001";
            await Settled("Filter again");
            var next = After((3, 3));
            List.Pick(3, 3);
            RemovePicked();
            await Settled("Take a row off");
            if (_list.Count != total - 1 || MatchCount != folders - 1 || Lead != next) throw new InvalidOperationException("The row after the one taken off is not picked.");
            var sorted = new WeakReference(_list);
            var names = new WeakReference(_list.Name);
            ClearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Settled("Clear list");
            _main.EndUndo();           // (its Undo holds the list for as long as it is offered)
            await Settled("Undo let go");
            long held = GC.GetTotalMemory(true);
            RenderReport.Add($"After collection {held / 1048576.0:F1} MiB, sorted list alive {sorted.IsAlive}, names alive {names.IsAlive}");
            bool cleared = _list.Count == 0 && !sorted.IsAlive && !names.IsAlive;
            if (!cleared) throw new InvalidOperationException("Cleared preview retained sorted rows.");

            // Removing rows by place, with and without a filter, must reserve their old names on disk.
            NameFilter.Clear();
            await Settled("Show all");
            var read = new FolderRead
            {
                Path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")),
                Entries = new List<FolderEntry> { new FolderEntry { Name = "a.jpg" }, new FolderEntry { Name = "b.txt" },
                    new FolderEntry { Name = "c.jpg" }, new FolderEntry { Name = "d.jpg" } }
            };
            var album = new AddedFolder(read.Path, FolderUse.Files);
            var empty = new AddedFolder(Path.Combine(read.Path, "Empty"), FolderUse.Files);
            var sample = RenameList.Empty.With(new[] { read }, true, null);
            // Empty folders share the next name's row or stand after the last name.
            var ahead = Enumerable.Range(1, 5).Select(n => new AddedFolder(Path.Combine(read.Path, n.ToString()), FolderUse.Files)).ToArray();
            SetList(sample.AddedWithFolders(0, ahead.Concat(new[] { album, empty }).ToArray(), default), sameFiles: false);
            await Settled("Group empty folders");
            if (!_rows[0].Above.Select(h => h.Number).SequenceEqual(Enumerable.Range(1, 6)) || _rows[1].Above != null ||
                _rows[3].Below?.Single().Path != empty.Path || VirtualizingPanel.GetScrollUnit(List) != ScrollUnit.Pixel)
                throw new InvalidOperationException("Misplaced empty folders.");
            SetList(sample.AddedWithFolders(0, new[] { album, empty }, default), sameFiles: false);
            await Settled("Show folders");
            NameFilter.Text = ".jpg";
            await Settled("Show pictures");
            var head = _rows[0].Above.Single();
            if (head.Path != album.Path || MatchCount != 3 || head.Names != Names(3, 4) || _rows[2].Below != null ||
                VirtualizingPanel.GetScrollUnit(List) != ScrollUnit.Item)
                throw new InvalidOperationException("Filtered folder headings include hidden names or folders.");

            // The old rows can be materialized until the filter finishes on the replacement list.
            SetList(sample, sameFiles: false);
            if (new Row(this, 0, 0).Kind != Words.Get("File")) throw new InvalidOperationException("Lost a row during filtering.");
            FolderUse_Click(new Button { DataContext = head }, new RoutedEventArgs());
            await Settled("Ungroup filtered names");
            if (_rows[0].Above != null || _uses?.IsOpen == true) throw new InvalidOperationException("Opened a stale folder.");
            SetList(sample.AddedWithFolders(0, new[] { album, empty }, default), sameFiles: false);
            await Settled("Restore filtered folders");
            RemoveFolder(1, ahead[0].Path);
            await Settled("Ignore old folder menu");
            if (_list.Added.Length != 2) throw new InvalidOperationException("A stale menu removed another folder.");
            List.Pick(new[] { 0, 2 });
            RemovePicked();
            await Settled("Take two pictures off");
            if (!_list.Name.SequenceEqual(new[] { "b.txt", "c.jpg" }) || MatchCount != 1 ||
                !_list.Folders[0].Others.Contains("a.jpg") || !_list.Folders[0].Others.Contains("d.jpg") ||
                sample.Folders[0].Others.Count != 0 || !_list.NamesByFolder().SequenceEqual(new[] { 0, 2, 0 }))
                throw new InvalidOperationException("Removing a filtered selection lost or freed the wrong names.");
            NameFilter.Clear();
            await Settled("Show remaining rows");
            List.Pick(0, 1);
            RemovePicked();
            await Settled("Remove every name");
            if (_list.Count != 0 || _list.Added.Length != 1 || _list.Added[0].Path != empty.Path)
                throw new InvalidOperationException("An empty folder left with the other folder's last name.");
            if (_rows.Count != 1 || _rows[0].IsName || _rows[0].Above?.Single().Path != empty.Path)
                throw new InvalidOperationException("Lost the last empty folder's heading.");
            SetList(sample.AddedWithFolders(0, new[] { album }, default), sameFiles: false);
            await Settled("Show one folder");
            List.Pick(new[] { 0, 2 });
            RemovePicked(others: true);
            await Settled("Keep two rows");
            if (!_list.Name.SequenceEqual(new[] { "a.jpg", "c.jpg" }) || !_list.Folders[0].Others.Contains("b.txt") ||
                !_list.Folders[0].Others.Contains("d.jpg")) throw new InvalidOperationException("Kept the wrong names.");
            List.Pick(0, 1);
            RemovePicked();
            await Settled("Release removed names");
            if (_list != RenameList.Empty) throw new InvalidOperationException("Retained names after their last folder left.");

            // A stopped run has a different order on screen and for Retry. The automatic sort
            // by failure and the user's next two clicks can all be in flight together.
            read.Entries = Enumerable.Range(0, Core.ParallelSort.Min).Select(i =>
                new FolderEntry { Name = $"IMG_{i:D5}.jpg", Modified = i + 1 }).ToList();
            SetList(RenameList.Empty.With(new[] { read }, true, null), sameFiles: false);
            await WaitForPreview("Prepare result");
            var plan = _shown;
            plan.State[0] = FileState.Renamed;
            plan.State[1] = FileState.Failed;
            var result = new Outcome { Stopped = true, Count = 1, Failed = 1, Left = _list.Count - 1, Rest = RenameRun.Left(plan, refused: true) };
            var retry = result.Rest.Single(a => a != null).ToArray();
            ShowDone(plan, result);
            var renamed = _list;
            SortBy("changed", true);
            SortBy("changed", false);
            await WaitForPreview("Sort result");
            if (_view == null || !_view.SequenceEqual(Enumerable.Range(0, read.Entries.Count)))
                throw new InvalidOperationException("The last column click lost its order.");
            SortBy("changed", true);
            ShowOnly(Only.Attention);
            await WaitForPreview("Filter result");
            if (_view?.Length != 1 || _view[0] != 1 || _done != result || result.FinishedGone || _list != renamed ||
                _shown != plan || !result.Rest.Single(a => a != null).SequenceEqual(retry))
                throw new InvalidOperationException("Sorting changed the result, its filter or the order of Retry.");
            var switches = Rules.Select(rule => rule.On).ToArray();
            if (Panes.SideUseful || BackBtn.Visibility != Visibility.Visible || StartOver.Visibility != Visibility.Visible)
                throw new InvalidOperationException("The result needs the full width and both footer actions.");
            Back_Click(null, null);
            await WaitForPreview("Leave stopped result");
            if (_done != null || _list.Count != read.Entries.Count - 1 || !switches.SequenceEqual(Rules.Select(rule => rule.On)))
                throw new InvalidOperationException("Back lost the rules or returned finished names after a stop.");
            ShowDone(_shown, new Outcome { Count = _list.Count });
            Back_Click(null, null);
            await WaitForPreview("Leave finished result");
            if (!_previewAgain || !switches.SequenceEqual(Rules.Select(rule => rule.On)) || !Panes.SideUseful)
                throw new InvalidOperationException("A new pass must keep the rules and require a fresh preview.");
            SetList(RenameList.Empty, sameFiles: false);
            await WaitForPreview("Clear result");
            RenderReport.Add("RENAME SCALE PASSED");

            // the letters of a new name are runs of a text, which are no visuals: a right-click on them asks for the row's menu too
            void RightClickLetters()
            {
                // A right-to-left page keeps the parts of the name together in one span (DiffText).
                var parts = Descend(List).OfType<TextBlock>().Where(text => text.IsVisible)
                    .Select(text => text.Inlines.FirstInline is Span name ? name.Inlines : text.Inlines)
                    .First(inlines => inlines.Count > 1);
                var asked = (ContextMenuEventArgs)typeof(ContextMenuEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new[] { typeof(object), typeof(bool), typeof(double), typeof(double) }, null).Invoke(new object[] { parts.FirstInline, true, 4.0, 4.0 });
                asked.RoutedEvent = ContextMenuService.ContextMenuOpeningEvent;
                parts.FirstInline.RaiseEvent(asked);
                if (!asked.Handled) throw new InvalidOperationException("No menu for a name.");
            }

            int Made()
            {
                int rows = 0;
                _rows.Each(row => rows++);
                return rows;
            }

            void CheckReview(int count, params int[] rows)
            {
                const int size = 250;
                var review = ReviewNames(_shown, _shown.Order, out _);
                if (review.Count != count) throw new InvalidOperationException("Incorrect review count.");
                foreach (int row in rows)
                {
                    int i = _included?[row] ?? row;
                    int start = row / size * size;
                    var page = review.Rows(start, Math.Min(count - start, size));
                    var item = page[row - start];
                    if (page.IndexOf(item) != row - start || item.Path != _list.PathOf(i) || item.Detail != _shown.NewName[i])
                        throw new InvalidOperationException("Incorrect review row.");
                }
            }
        }
    }
}
