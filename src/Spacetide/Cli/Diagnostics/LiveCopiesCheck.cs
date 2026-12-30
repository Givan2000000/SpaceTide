using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Cli;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // --view dupes --action live-check[:sets]: what a search of a full drive finds, given to the page faster than it can be looked
    // at.  The window has to answer all the while, everything found is listed soon, and a pause leaves nothing coming in.
    public partial class DuplicatesView
    {
        /// <summary>Sets like those of a drive with many builds and much music on it: most of two or three, some of hundreds.</summary>
        static (FileTree Tree, List<(DupFile First, DupFile Copy, bool New)> Found, int Sets) FindsForTest(int sets)
        {
            var (tree, made) = DemoCopies.Make(AppState.I.Tree, sets * 8 / 3);
            var files = new Queue<DupFile>(made.SelectMany(group => group.Files));
            var random = new Random(7);
            var groups = new List<List<DupFile>>();
            while (files.Count > 1 && groups.Count < sets)
            {
                int count = Math.Min(files.Count, groups.Count % 110 == 50 ? 263 : 2 + random.Next(3) / 2);
                groups.Add(Enumerable.Range(0, count).Select(_ => files.Dequeue()).ToList());
            }
            var found = new List<(DupFile, DupFile, bool)>();
            // (several readers: the copies of the sets that are read together come in any order)
            for (int i = 0; i < groups.Count; i += 400)
            {
                var some = groups.Skip(i).Take(400).ToList();
                var next = some.SelectMany((group, at) => Enumerable.Repeat(at, group.Count - 1)).OrderBy(_ => random.Next()).ToList();
                var given = new int[some.Count];
                foreach (int at in next) found.Add((some[at][0], some[at][++given[at]], given[at] == 1));
            }
            return (tree, found, groups.Count);
        }

        bool _heldForTest;

        LiveResults SearchForTest(FileTree tree)
        {
            _cts = new CancellationTokenSource();
            _searchTree = tree;
            _groups = new List<DuplicateGroup>();
            Marks = new CopyMarks(tree, _groups);
            FoundPlaces(tree, DemoCopies.Places, DemoCopies.Places.Select(tree.FindByPath).ToArray());
            _clock = Stopwatch.StartNew();
            _pause = new WorkPause();
            _searchLocations = ScanSet.Describe(_target);
            _progress = new DupProgress { Stage = "Comparing full contents", Candidates = 203090, Sampled = 203090, Done = 158557, BytesToHash = 6_200_000_000, BytesHashed = 3_100_000_000 };
            var live = _live = new LiveResults();
            ShowLive();
            ShowState();
            return live;
        }

        internal async Task<bool> CheckLive(string output, int sets)
        {
            var lines = new List<string>();
            int failed = 0;
            void Note(bool ok, string what)
            {
                if (!ok) failed++;
                lines.Add((ok ? "PASS " : "FAIL ") + what);
            }
            var (tree, found, count) = FindsForTest(sets);
            var live = SearchForTest(tree);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var safety = new DuplicateSafety(Enumerable.Empty<string>());

            // how long the window takes to answer, asked as a key or the mouse does
            var waits = new List<double>();
            using var ended = new CancellationTokenSource();
            var asking = Task.Run(() =>
            {
                while (!ended.IsCancellationRequested)
                {
                    var asked = Stopwatch.StartNew();
                    try { Dispatcher.Invoke(() => { }, DispatcherPriority.Input, ended.Token); }
                    catch (OperationCanceledException) { return; }
                    lock (waits) waits.Add(asked.Elapsed.TotalMilliseconds);
                    Thread.Sleep(5);
                }
            });
            double busy = Process.GetCurrentProcess().UserProcessorTime.TotalMilliseconds;
            var clock = Stopwatch.StartNew();
            foreach (var (first, copy, isNew) in found) live.Found(first, copy, isNew, safety, tree);
            double sent = clock.Elapsed.TotalMilliseconds;
            _timer.Start();
            var shown = new List<string>();
            while (Marks.Copies < found.Count && clock.Elapsed.TotalSeconds < 45)
            {
                await Task.Delay(100);
                if (shown.Count < clock.Elapsed.TotalSeconds) shown.Add($"{Marks.Copies:N0}");
            }
            double took = clock.Elapsed.TotalSeconds;
            busy = Process.GetCurrentProcess().UserProcessorTime.TotalMilliseconds - busy;
            ended.Cancel();
            await asking;
            _timer.Stop();
            await Map.Lighting;
            double[] sorted;
            lock (waits) sorted = waits.OrderBy(ms => ms).ToArray();
            double At(double share) => sorted.Length == 0 ? double.NaN : sorted[(int)((sorted.Length - 1) * share)];
            lines.Add($"{count:N0} sets, {found.Count:N0} copies found: listed after {took:0.0} s, {busy:N0} ms of processor time");
            lines.Add($"an answer took {At(0.5):0.0} ms (median), {At(0.95):0.0} (95 of 100), {At(1):0.0} at most; asked {sorted.Length:N0} times, {sorted.Where(ms => ms > 50).Sum() / 10 / took:0} % of the time in waits of over 50 ms");
            lines.Add("copies shown after each second: " + string.Join(", ", shown.Take(40)));
            lines.Add($"Feeding all matches to the window in one pass took {sent:N1} ms before the first list update.");
            Note(Marks.Copies == found.Count && Marks.Sets == count, $"all that was found is listed ({Marks.Copies:N0} of {found.Count:N0})");
            Note(took < 5, $"it is listed soon after it is found ({took:0.0} s)");
            Note(At(0.95) < 50 && At(1) < 250, $"the window answers all the while ({At(0.95):0} ms, {At(1):0} at most)");
            Note(CopySummary(1, 1) == Words.Get("1 copy in 1 set") &&
                CopySummary(7, 1) == string.Format(Words.Get("{0} copies in 1 set"), 7) &&
                CopySummary(7, 3) == string.Format(Words.Get("{0} copies in {1} sets"), 7, 3), "one set stays singular with several extra copies");
            const string path = @"C:\A long common folder name near the root of the drive\Backups\Set 003\inner\2024\same.bin";
            var shortened = new PathText { PreferParents = true, Path = path };
            shortened.Measure(new Size(260, 30));
            Note(((TextBlock)shortened.Children[0]).Text.Contains(@"Set 003\inner\2024\") && Equals(shortened.ToolTip, path),
                "the narrow list shows the folders nearest each copy and keeps the full path in the tip");
            await CheckGrowing(tree, found, safety, Note);
            File.WriteAllLines(output + ".live.txt", lines.Concat(new[] { "", failed == 0 ? "LIVE COPIES PASSED" : "LIVE COPIES FAILED: " + failed }));
            return failed == 0;
        }

        /// <summary>What someone does in the list stays as it is while half of all copies come to it, most of them to sets above the ones in view.</summary>
        async Task CheckGrowing(FileTree tree, List<(DupFile First, DupFile Copy, bool New)> found, DuplicateSafety safety, Action<bool, string> note)
        {
            var live = SearchForTest(tree);
            async Task Give(int half)
            {
                for (int i = half; i < found.Count; i += 2) live.Found(found[i].First, found[i].Copy, found[i].New, safety, tree);
                await Shown();
            }
            async Task Shown()
            {
                var clock = Stopwatch.StartNew();
                do
                {
                    await Task.Delay(50);
                    live.Drain(this);
                } while (live.Behind && clock.Elapsed.TotalSeconds < 10);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            await Give(0);
            Panes.SideOpen = true;
            ShowMap();
            // Count independently by path, including copies in subfolders of each location.
            var counts = new int[_places.Length];
            foreach (var group in _groups)
                foreach (var member in group.Files)
                    for (int i = 0; i < _places.Length; i++)
                        if (ScanSet.Contains(_places[i].Path, member.Path)) { counts[i]++; break; }
            int most = Array.IndexOf(counts, counts.Max());
            note(MostCopies() == most && _place == most && Map.Folder == _places[most].Node, "a fresh search starts at the location with the most copies");
            int chosen = most == 0 ? 1 : 0;
            PlaceMenu().Items.OfType<MenuItem>().ElementAt(chosen).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            note(_place == chosen && Map.Folder == _places[chosen].Node, "the map shows the location chosen while searching");
            // (with rows of two heights WPF goes through every row of the list at each layout, and does not know where one of them is)
            var before = Settings.Current.RowRoom;
            foreach (RowRoom room in Enum.GetValues(typeof(RowRoom)))
            {
                Settings.Current.RowRoom = room;
                LayoutMetrics.Apply();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                var heights = Enumerable.Range(0, 30).Select(i => Results.ItemContainerGenerator.ContainerFromIndex(i) as RangeItem).Where(item => item != null).Select(item => item.ActualHeight).Distinct().ToList();
                note(heights.Count == 1, $"{room}: all rows are as high as each other ({string.Join(", ", heights)})");
            }
            Settings.Current.RowRoom = before;
            LayoutMetrics.Apply();
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            int rows = Results.Items.Count, set = _groups.FindIndex(_groups.Count / 2, group => group.Files.Count > 4), place = _starts[set] + 3;
            var file = _groups[set].Files[2];
            var marked = _groups[set].Files[3];
            Results.PickOne(place);
            V.ToTop(Results, place);
            Results.UpdateLayout();
            RangeItem Row() => Results.ItemContainerGenerator.ContainerFromIndex(Results.SelectedIndex) as RangeItem;
            double Top() => Row()?.TranslatePoint(new Point(), Results).Y ?? double.NaN;
            MarkByHand(_groups[set], marked, true);
            Row().Focus();
            bool focused = Row().IsKeyboardFocused;
            double top = Top();
            var row = (DupRow)Row().Content;

            // while the mouse is down in the list no row is taken from under it
            _heldForTest = true;
            for (int i = 1; i < found.Count / 2; i += 2) live.Found(found[i].First, found[i].Copy, found[i].New, safety, tree);
            for (int i = 0; i < 6; i++) { await Task.Delay(50); live.Drain(this); }
            note(Results.Items.Count == rows && Marks.Copies > found.Count / 2, $"the rows wait while the mouse is down ({Results.Items.Count:N0} of {rows:N0} rows, {Marks.Copies:N0} copies counted)");
            _heldForTest = false;
            await Shown();
            int now = Results.SelectedIndex;
            for (int i = (found.Count / 2) | 1; i < found.Count; i += 2) live.Found(found[i].First, found[i].Copy, found[i].New, safety, tree);
            await Shown();
            note(Results.Items.Count == _groups.Sum(group => 1 + group.Files.Count) && Marks.Copies == found.Count, $"all rows are there ({Results.Items.Count:N0}, before {rows:N0})");
            note(now > place && Results.PickedCount == 1 && Picked().First().File == file && ReferenceEquals(Row()?.Content, row), $"the same copy stays picked (row {place:N0}, now {Results.SelectedIndex:N0})");
            note(Math.Abs(Top() - top) < 1, $"it stays where it is on the screen ({top:0.0}, now {Top():0.0})");
            note(focused && Row()?.IsKeyboardFocused == true, $"the keyboard stays on its row ({focused}, now {Keyboard.FocusedElement?.GetType().Name})");
            note(marked.Selected && Marks.Marked == 1, "what was marked stays marked");
            ShowMap();
            note(_place == chosen && Map.Folder == _places[chosen].Node, "more finds leave the map at the chosen location");
            bool right = true;
            for (int spot = 0, i = 0; i < _groups.Count; i++)
                for (int copy = -1; copy < _groups[i].Files.Count; copy++, spot++)
                    right &= _rows.Peek(spot) is DupRow listed && listed.Group == _groups[i] && listed.File == (copy < 0 ? null : _groups[i].Files[copy]) && listed.Position == spot;
            note(right, "each row is the copy that belongs there");
            note(Largest(12).Select(set => set.Group).SequenceEqual(_groups.OrderByDescending(Marks.Frees).Take(12)),
                "the largest sets have the same order as a full sort, including ties");
            int shown = Marks.Copies;
            await Task.Delay(300);
            live.Drain(this);
            note(Marks.Copies == shown && !live.Behind, "nothing more comes in when nothing more is found");
        }
    }
}
