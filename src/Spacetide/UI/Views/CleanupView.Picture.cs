#if TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The page in one of its states, for a picture.
    internal partial class CleanupView
    {
        public async void PrepareForRender(string action)
        {
            // The page checks supply their own rows. A pending picture must not select one of those.
            if (!NothingRunningForScreenshots || _items == null || action is "clean-check" or "clean-lists-check") return;
            while (!DevReady) await Task.Delay(10);
            CleanRow.RightsInPicture = action != "rights";
            Refilter();
            foreach (var row in _rows) row.Changed();
            if (await PictureOfLists(action)) return;
            var temp = _rows.First(row => row.Item.PreviewTempFiles);
            if (action is null or "marked" or "folders" or "rights" or "row-menu") Choose(temp);
            switch (action)
            {
                case "marked":
                case "mark-menu":
                case "confirm":
                    Mark(SuggestedRows().ToList(), true);
                    if (action == "marked") Act(temp);
                    if (action == "confirm") temp.Mark(true);
                    break;
                case "folders": Act(temp); break;
                case "tool": Choose(ToolRows().First(row => row.Item.Id == "component-store")); break;
                case "build": Choose(_builds[0]); break;
                case "places": Choose(_rows.First(row => row.Item.Id == "discord-cache")); break;
                case "command": Choose(_rows.First(row => row.Item.Command.Length > 0)); break;
                case "running": Choose(_rows.First(row => row.Blocked)); break;
                case "filtered": _filter.Text = "cache"; break;
                case "no-match": _filter.Text = "zebra"; break;
                case { } typed when typed.StartsWith("find:"): _filter.Text = typed.Substring(5); break;
                case "folded": FoldAll(true); break;
                case "nothing":
                    foreach (var row in _rows.Where(row => row.Cleans)) (row.Item.Bytes, row.Item.Files) = (0, 0);
                    ShowBuilds(_searched, new List<DevFolder>(), string.Format(Words.Get("No build folders found in {0}."), LocationButton.Label(_source)));
                    break;
                case "measuring":
                    _measuring = true;
                    foreach (var row in _rows.Where((row, i) => i % 3 == 1)) row.Measuring = true;
                    MeasureAgain.Content = Words.Get("Stop");
                    Refilter();
                    break;
                case "many":
                    var some = _builds.Select(row => row.Folder).ToArray();
                    ShowBuilds(_searched, Enumerable.Range(0, 3000).Select(i => new DevFolder
                    {
                        Node = some[i % 3].Node, Kind = some[i % 3].Kind, LastChange = some[i % 3].LastChange, Files = 40 + i, Reclaimable = some[i % 3].Reclaimable / (i + 1), Total = some[i % 3].Reclaimable,
                        Path = @"C:\Users\Alex\source\repos\a-project-with-quite-a-long-name-" + i + @"\packages\server\node_modules",
                    }).ToList(), null);
                    break;
            }
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (action == "marked") await Folders.MarkSome();
            if (action == "confirm") Mark(_builds.Take(1), true);
            if (action == "confirm") Ask(Everything().Where(row => row.Marked != false).Select(row => new Job { Row = row, Bytes = row.MarkedBytes, Files = row.MarkedFiles }).ToList(), Waiting(), 0);
            if (action == "confirm-one") Ask(new List<Job> { new Job { Row = _builds[0], Bytes = _builds[0].Bytes, Files = _builds[0].Files } }, null, 0);
            if (action is "done" or "stopped" or "cleaned") ShowSampleResult(action == "stopped");
            if (action == "cleaned") { _headings[CleanRow.Done].Folded = false; Refilter(); }
            if (action == "picked") Mark(SuggestedRows().Where(row => row.CanMark), true);
            if (action?.StartsWith("wash") == true) ShowSampleWash(int.Parse(action.Substring(4)) / 100.0);
            if (action == "mark-menu") DrawMenu(MarkChoices(), MarkMenu.TranslatePoint(new Point(0, MarkMenu.ActualHeight + 4), Dialogs.PictureIn));
            if (action == "source-menu") DrawMenu(SourceMenu(), _sourceMenu.TranslatePoint(new Point(0, _sourceMenu.ActualHeight + 4), Dialogs.PictureIn));
            if (action == "row-menu") DrawMenu(RowMenu(Items, temp), new Point(260, 190));
        }

        /// <summary>What is clean already stands under one folded heading at the end, and goes back to its group once there is something in it.</summary>
        internal async Task CheckClean(Action<bool, string> check)
        {
            while (!DevReady || _measuring) await Task.Delay(20);
            var emptied = _rows.Where(row => row.CanMark && row.Bytes > 0).Take(3).ToList();
            var were = emptied.Select(row => (row.Item.Bytes, row.Item.Files)).ToList();
            var done = _headings[CleanRow.Done];
            int before = done.Under.Count;
            long free = _items.Sum(item => item.Bytes);
            Mark(emptied, true);
            check(_free.Picture.PartsForTest.Values is { Length: 2 } room && room[1] > 0, "Cleanup: what is marked stands on the free space bar");
            Mark(emptied, false);
            foreach (var row in emptied) (row.Item.Bytes, row.Item.Files) = (0, 0);
            Refilter();
            check(done.Under.Count == before + 3 && done.Folded && Items.Items.Contains(done) && !emptied.Any(Items.Items.Contains), $"Cleanup: {done.Under.Count} clean rows are under one folded heading");
            check(Items.Items.IndexOf(done) == Items.Items.Count - 1, "Cleanup: that heading is the last one");
            Fold(done, false);
            check(emptied.All(Items.Items.Contains), "Cleanup: opened, it lists them");
            Fold(done, true);
            _filter.Text = Words.Get(CleanRow.Done);
            check(!done.Folded && emptied.All(Items.Items.Contains), "Cleanup: a filter opens the folded section with matches");
            Fold(done, true);
            Refilter();
            check(done.Folded && Items.Items.Contains(done) && !emptied.Any(Items.Items.Contains), "Cleanup: a section can be folded while filtered and stays folded on refresh");
            FoldAll(false);
            check(emptied.All(Items.Items.Contains), "Cleanup: Expand all shows the matching rows");
            FoldAll(true);
            check(!emptied.Any(Items.Items.Contains), "Cleanup: Collapse all hides the matching rows");
            Fold(done, false);
            _filter.Clear();
            check(done.Folded && !emptied.Any(Items.Items.Contains), "Cleanup: clearing the filter restores the earlier folds");
            for (int i = 0; i < emptied.Count; i++) (emptied[i].Item.Bytes, emptied[i].Item.Files) = were[i];
            Refilter();
            check(done.Under.Count == before && emptied.All(Items.Items.Contains) && _items.Sum(item => item.Bytes) == free, "Cleanup: with something in them again they are back in their groups");
        }

        async void ShowSampleWash(double share)
        {
            var going = SuggestedRows().Where(row => row.CanMark).Concat(_builds).ToList();
            var card = _main.ShowBusy("clean", string.Format(Words.Get("Cleaning {0} ({1} of {2})…"), going[0].Name, 1, going.Count), () => { }, holdsResults: false, pause: new WorkPause(), about: Words.Get("Files that are in use are skipped."));
            var wash = new Washing(going.ConvertAll(row => (row.Name, row.Bytes, true, row.Hue))) { Height = _main.ActualHeight < 760 ? 160 : 210, Drive = _drives.Of(@"C:\") };
            card.Shows(wash);
            double left = share * going.Sum(row => row.Bytes);
            for (int i = 0; i < going.Count && left > 0; left -= going[i++].Bytes) wash.Take(i, (long)Math.Min(left, going[i].Bytes));
            if (share > 0 && share < 1) wash.Take(going.FindLastIndex(row => wash.TakenForTest(going.IndexOf(row))), 0);
            card.Update(null, share, string.Format(Words.Get("{0} files removed, {1} freed"), "4,812", Format.Bytes((long)(share * going.Sum(row => row.Bytes)))) + "\n" + @"C:\Users\Alex\AppData\Local\Temp");
            if (share >= 1) await wash.Finish();
        }

        /// <summary>What is marked, cleaned in so many seconds for a film: nothing is deleted.</summary>
        internal async Task FilmCleaning(double seconds, Func<double, Task> wait)
        {
            var going = Everything().Where(row => row.Marked != false).ToList();
            double all = going.Sum(row => row.MarkedBytes);
            long files = going.Sum(row => (long)row.MarkedFiles);
            var card = _main.ShowBusy("clean", string.Format(Words.Get("Cleaning {0} ({1} of {2})…"), going[0].Name, 1, going.Count), () => { }, holdsResults: false, pause: new WorkPause(), about: Words.Get("Files that are in use are skipped."));
            var drive = _drives.Of(@"C:\");
            long before = drive.FreeBytes;
            var wash = new Washing(going.ConvertAll(row => (row.Name, row.MarkedBytes, true, row.Hue))) { Height = _main.ActualHeight < 760 ? 160 : 210, Drive = drive };
            card.Shows(wash);
            await wait(0.5);
            double gone = 0;
            for (int i = 0; i < going.Count; i++)
            {
                double own = going[i].MarkedBytes, time = Math.Max(0.16, seconds * Math.Sqrt(own) / going.Sum(row => Math.Sqrt(row.MarkedBytes)));
                int steps = Math.Max(1, (int)(time / 0.016));
                for (int k = 1; k <= steps; k++)
                {
                    double here = own * k / steps, share = (gone + here) / all;
                    if (k < steps) wash.Take(i, (long)here);
                    card.Update(string.Format(Words.Get("Cleaning {0} ({1} of {2})…"), going[i].Name, i + 1, going.Count), share,
                        string.Format(Words.Get("{0} files removed, {1} freed"), ((long)(files * share)).ToString("N0"), Format.Bytes((long)(gone + here))) );
                    await wait(time / steps);
                }
                wash.Take(i, 0);
                gone += own;
            }
            await wash.Finish();
            await wait(0.6);
            card.Dispose();
            drive.FreeBytes = before + (long)all;
            _result = new CleanupOutcome.Result { Took = TimeSpan.FromSeconds(5.6), Drive = @"C:\", FreeBefore = before, ChartsAreOld = true };
            if (Actions.Film != null && AppState.I.Tree is FileTree tree)   // (the map of the film's drive closes too)
            {
                var nodes = going.Where(row => row.Item != null).SelectMany(row => row.Item.Folders).Select(tree.FindByPath).Where(node => node > 0).Distinct().ToList();
                var paths = nodes.ConvertAll(node => tree.GetPath(node));
                tree.VolumeFreeBytes += (long)all;
                tree.RemoveMany(nodes);
                AppState.I.NotifyDataChanged();
                await AppState.I.TakeOff(paths);
            }
            foreach (var row in going)
            {
                _result.Lines.Add(new CleanupOutcome.Line(row, row.MarkedBytes, 0));
                if (row.Item != null) row.Item.Bytes = 0;
            }
            Refilter();
            Outcome.Show(_result, _drives);
            ShowSide();
        }

        void ShowSampleResult(bool stopped)
        {
            var went = SuggestedRows().Where(row => row.CanMark).Concat(_rows.Where(row => row.Item.PreviewTempFiles)).ToList();
            _result = new CleanupOutcome.Result { Took = TimeSpan.FromSeconds(5.6), Drive = @"C:\", FreeBefore = _drives.Of(@"C:\").FreeBytes, ChartsAreOld = true, Stopped = stopped,
                More = stopped ? Words.Get("Items that were not reached are still marked.") : null };
            foreach (var row in went)
            {
                long left = row.Item.PreviewTempFiles ? row.Bytes / 9 : 0;
                _result.Lines.Add(new CleanupOutcome.Line(row, row.Bytes - left, row.Item.PreviewTempFiles ? 107 : 0));
                row.Item.Bytes = left;
                row.Changed();
            }
            _drives.Of(@"C:\").FreeBytes += _result.Freed;
            Refilter();
            Outcome.Show(_result, _drives);
            ShowSide();
        }

        /// <summary>A menu as it would open, drawn over the page: one that is open is no part of a picture.</summary>
        internal static void DrawMenu(ContextMenu menu, Point at)
        {
            var lines = new StackPanel { MinWidth = 200 };
            foreach (var line in menu.Items.Cast<UIElement>().ToList())
            {
                menu.Items.Remove(line);
                lines.Children.Add(line);
            }
            var card = new Plate
            {
                Style = V.StyleOf("PopCard"), Padding = new Thickness(5), Child = lines, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(at.X, at.Y, 0, 0),
            };
            System.Windows.Documents.TextElement.SetFontSize(card, 13);
            Grid.SetRowSpan(card, Dialogs.PictureIn.RowDefinitions.Count);
            Grid.SetColumnSpan(card, 2);
            Dialogs.PictureIn.Children.Add(card);
        }
    }
}
#endif
