#if TESTS   // the developer copy only: screenshots use it
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Cli;
using Spacetide.Core;
using Spacetide.Core.Duplicates;

namespace Spacetide.UI.Views
{
    public partial class DuplicatesView : IRenderPrep
    {
        /// <summary>
        /// Screenshots: --view dupes --action "copies|step|step": the sets of the made-up PC, or "copies:20000" so many more, or
        /// "none" for a search that found nothing; then "mark:Newest" (or Oldest, ShortestPath, FastestDrive), "pick:3" or
        /// "pick:0-14", "unpick", "check:2" marks that row, "filter:lis", "changed" chooses another location, "searching", "paused", "queued",
        /// "stopped", "unread" (3 files could not be read), "menu:mark" (or set, row, options), "remove", "erase", "links", "done", "done-links", "failed",
        /// "no-bin" (Windows could recycle only some), "erased", "folders", and after it
        /// "row:1", "unfold:1", "share:100", "nothing", "working", "compare", "find:tram", "keep", "menu:share" (or folder, mark, delete, file).
        /// </summary>
        public void PrepareForRender(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            var steps = action.Split('|').Select(step => step.Split(new[] { ':' }, 2)).Select(step => (Do: step[0], With: step.Length > 1 ? step[1] : "")).ToList();
            SetLocations(string.Join("|", DemoCopies.Places));
            _searched = (_target, SizePickerDefault, true);
            _took = TimeSpan.FromSeconds(6.4);
            if (steps[0].Do == "none") { ShowResults(); return; }
            int.TryParse(steps[0].With, out int more);
            (_searchTree, _groups) = DemoCopies.Make(AppState.I.Tree, more);
            Marks = new CopyMarks(_searchTree, _groups);
            _found = _groups.ToList();
            FoundPlaces(_searchTree, DemoCopies.Places, DemoCopies.Places.Select(_searchTree.FindByPath).ToArray());
            ShowResults();
            foreach (var (what, with) in steps.Skip(1)) Step(what, with);
        }

        static long SizePickerDefault => Controls.SizePicker.Megabyte;

        void Step(string what, string with)
        {
            int Row() => int.Parse(with);
            switch (what)
            {
                case "mark": Apply((KeepRule)Enum.Parse(typeof(KeepRule), with), _groups, chosen: false); break;
                case "pick":
                    var ends = with.Split('-').Select(int.Parse).ToArray();
                    Results.SelectedIndex = ends[0];
                    if (ends.Length > 1) Results.Pick(ends[0], ends[1]);
                    break;
                case "unpick": SelectNone_Click(null, null); break;
                case "check": ((DupRow)Results.Items[Row()]).Marked = true; break;
                case "filter": FilterBox.Text = with; ListSets(); ShowState(); break;
                case "changed": SetLocations(string.Join("|", DemoCopies.Places) + @"|E:\Backup"); break;
                case "stopped": _stoppedEarly = true; ShowState(); break;
                case "unread": _unread = Copies(3, "1 file could not be read", "{0} files could not be read"); ShowResults(); break;
                case "menu": Menu(with); break;
                case "compare": OpenCompare(); break;
                case "row": _folderList.List.SelectedIndex = Row(); break;
                case "unfold": _folderList.Unfold((FolderSets.Row)_folderList.List.Items[Row()], open: true); break;
                case "share": ((RadioButton)Alike.Choices[Array.IndexOf(FolderSets.Choices, Row())]).IsChecked = true; break;
                case "working": (_sets, _folding) = (null, new System.Threading.CancellationTokenSource()); ShowState(); break;
                case "nothing": _sets.Clear(); ListFolders(); ShowState(); break;
                case "keep": KeepFolders(_sets, Shortest); break;
                case "find": FilterBox.Text = with; Filter_Changed(null, null); break;
                case "searching": case "paused": case "queued": ShowSearching(what); break;
                case "remove": case "erase": case "links": ShowCard(what); break;
                case "done": case "done-links": case "failed": case "no-bin": case "erased": ShowDoneForTest(what); break;
                case "folders": ShowFoldersForTest(with); break;
                default: throw new ArgumentException("Unknown step: " + what);
            }
        }

        /// <summary>Works the folders out at once, so the picture has them; then "compare", "menu:mark", "menu:row", "menu:share", "menu:delete" or "swap".</summary>
        void ShowFoldersForTest(string with)
        {
            SetUpFolders();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _similar = new SimilarFolders(_searchTree, _places.Select(place => place.Node).ToArray(), _found, _searched.Least, default);
            _sets = _similar.List(_folderList.Percent, default);
            _foldTook = _found.Count > 1000 ? clock.Elapsed : TimeSpan.FromSeconds(0.3);   // (a long list says what it took)
            foreach (var match in _sets.SelectMany(set => set.Pairs)) match.TakeLines(FolderMatch.Of(_similar, match.Left, match.Right, files: true));
            ListFolders();
            FoldersTab.IsChecked = true;
        }

        void Menu(string of)
        {
            var (button, menu) = of switch
            {
                "mark" => (SelectTools, MarkMenu()),
                "options" => (ShowOptions, null),
                "folder" => (CompareBtn, _folderList.RowMenu()),
                "delete" => (_compare.DeleteBtn, _compare.DeleteMenu()),
                "file" => (_compare.DeleteBtn, _compare.RowMenu((FolderCompare.Line)_compare.List.Items[0])),
                "set" => (SelectTools, SetMenu(_groups[_order[0]])),
                _ => (SelectTools, RowMenu()),
            };
            if (menu == null) { button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); return; }
            menu.PlacementTarget = button;
            menu.IsOpen = true;
        }

        void ShowSearching(string how)
        {
            _cts = new System.Threading.CancellationTokenSource();
            var rows = new System.Collections.ObjectModel.ObservableCollection<DupRow>();
            _groups = _groups.Take(7).ToList();
            Marks = new CopyMarks(_searchTree, _groups);
            foreach (var group in _groups)
            {
                rows.Add(new DupRow(this, group, null));
                foreach (var file in group.Files) rows.Add(new DupRow(this, group, file));
            }
            ShowLive(rows);
            ShowState();
            if (how == "queued")
            {
                ShowQueued();
                return;
            }
            _clock = new System.Diagnostics.Stopwatch();
            _pause = new WorkPause();
            _pause.Set(how == "paused");
            _searchLocations = ScanSet.Describe(_target);
            _progress = new DupProgress { Stage = "Comparing full contents", Reading = new[] { _groups[1].Files[1] } };
            _progress.Candidates = 41870;
            _progress.Sampled = 41870;
            _progress.Done = 15902;
            _progress.BytesToHash = 6_200_000_000;
            _progress.BytesHashed = 2_360_000_000;
            UpdateProgress();
            SoFar.Show(TimeSpan.FromSeconds(2.4));
        }

        /// <summary>The question's card over the page, as its window shows it.</summary>
        async void ShowCard(string of)
        {
            await ReadDrives();
            ShowQuestion = window =>
            {
                var card = (FrameworkElement)window.Content;
                window.Content = null;
                card.LayoutTransform = null;
                card.HorizontalAlignment = HorizontalAlignment.Center;
                card.VerticalAlignment = VerticalAlignment.Center;
                Page.Children.Add(new Grid { Background = (System.Windows.Media.Brush)FindResource("Scrim"), Children = { card } });
            };
            var owner = Window.GetWindow(this);
            var (plan, elsewhere) = Plan(of.StartsWith("links"));
            if (of.StartsWith("links")) AskLinks(owner, plan, elsewhere, out _);
            else AskRemove(owner, plan, permanent: of == "erase");
        }

        void ShowDoneForTest(string how)
        {
            bool links = how == "done-links", erased = how == "erased";
            var (plan, _) = Plan(links);
            var run = new DoneRun { Going = plan, Links = links, Permanent = erased, Took = TimeSpan.FromSeconds(1.9), Log = "demo" };
            for (int i = 0; i < plan.Count; i++)
                if (how == "failed" && i % 9 == 3) plan[i].Problem = CopyStatus.Reason("content changed since the search");
                else if (how == "no-bin" && i % 3 != 0)
                {
                    plan[i].Problem = CopyStatus.Reason(ShellRecycle.NoBin);
                    run.NoBin.Add(plan[i].Copy);
                }
                else
                {
                    plan[i].Done = Words.Get(links ? "Hard link" : erased ? "Deleted" : "Moved");
                    if (links) run.Linked.Add(plan[i]);
                    else if (!erased) run.Recycled++;
                }
            NoteGone(run, _searchTree);
            ShowDone(run);
        }
    }
}
#endif
