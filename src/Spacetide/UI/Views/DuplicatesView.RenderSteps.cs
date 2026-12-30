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
        /// "listed" (searching, with every set listed), "samples" (large sets compared by samples), "drive" (in Google Drive), "cloud" (in a folder of OneDrive),
        /// "stopped", "unread" (3 files could not be read), "menu:mark" (or set, row, options), "remove", "erase", "links", "done", "done-links", "failed",
        /// "no-bin" (Windows could recycle only some), "erased", "folders", and after it
        /// "row:1", "unfold:1", "share:100", "nothing", "working", "compare", "find:tram", "keep", "menu:share" (or folder, mark, delete, file).
        /// </summary>
        public void PrepareForRender(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            var steps = action.Split('|').Select(step => step.Split(new[] { ':' }, 2)).Select(step => (Do: step[0], With: step.Length > 1 ? step[1] : "")).ToList();
            SetLocations(string.Join("|", DemoCopies.Places));
            _searched = (_target, SizePickerDefault, true, WholeContents.IsChecked != true);
            _took = TimeSpan.FromSeconds(6.4);
            if (steps[0].Do == "none")
            {
                ShowResults();
                foreach (var (what, with) in steps.Skip(1)) Step(what, with);
                return;
            }
            int.TryParse(steps[0].With, out int more);
            (_searchTree, _groups) = DemoCopies.Make(AppState.I.Tree, more);
            Marks = new CopyMarks(_searchTree, _groups);
            _found = _groups.ToList();
            FoundPlaces(_searchTree, DemoCopies.Places, DemoCopies.Places.Select(_searchTree.FindByPath).ToArray());
            ShowResults();
            foreach (var (what, with) in steps.Skip(1)) Step(what, with);
        }

        static long SizePickerDefault => Controls.SizePicker.Megabyte;

        /// <summary>A row that is pointed at outlines all of its copies on the map, and it says where those are that the map does not have.</summary>
        internal void CheckPointing(Action<bool, string> check)
        {
            var chart = Map.ChartForTest;
            bool Here(string path) => ScanSet.Contains(_places[_place].Path, path);
            var rows = Results.Items.Cast<object>().OfType<DupRow>().ToList();
            var apart = rows.First(row => row.File == null && row.Group.Files.Count(file => Here(file.Path)) > 1 && row.Group.Files.Any(file => !Here(file.Path)));
            int here = apart.Group.Files.Count(file => Here(file.Path)), all = apart.Group.Files.Count;
            string Outlined() => string.Join(", ", chart.SetForTest.Nodes.Select(_searchTree.GetPath).OrderBy(path => path, StringComparer.Ordinal));
            string copies = string.Join(", ", apart.Group.Files.Select(file => file.Path).Where(Here).OrderBy(path => path, StringComparer.Ordinal));
            PointAt(apart);
            check(Outlined() == copies && chart.SetForTest.Alike, $"Duplicates: pointing at a set outlines its {here} copies on the map alike: {Outlined()}");
            double height = Map.Height;
            Map.Height = Map.ActualHeight * 0.6;
            Map.UpdateLayout();
            check(Outlined() == copies, "Duplicates: a map drawn anew in another size outlines the same copies: " + Outlined());
            Map.Height = height;
            Map.UpdateLayout();
            check(Map.ToldForTest == Elsewhere(apart.Group) && Map.ToldForTest.StartsWith(string.Format(Words.Get("{0} of {1} copies are here"), here, all)), "Duplicates: it says where the other copies are: " + Map.ToldForTest);
            var one = rows.First(row => row.File != null && row.Group == apart.Group && Here(row.File.Path));
            PointAt(one);
            check(Outlined() == copies && !chart.SetForTest.Alike && chart.PointedForTest == one.File.Node, "Duplicates: pointing at one copy outlines it, and the others thinner");
            var whole = rows.First(row => row.File == null && row.Group.Files.All(file => Here(file.Path)));
            PointAt(whole);
            check(Map.ToldForTest == null && chart.SetForTest.Nodes.Length > 0, "Duplicates: a set that is all on the map needs no words");
            PointAt(null);
            check(Map.ToldForTest == null && chart.SetForTest.Nodes.Length == 0, "Duplicates: nothing pointed at outlines nothing");
        }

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
                case "point": PointAt((DupRow)Results.Items[Row()]); break;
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
                case "samples":
                    foreach (var file in _groups.Where(group => group.Size >= DuplicateFinder.LikelySize).SelectMany(group => group.Files)) file.Likely = true;
                    (_sampled, WholeContents.IsChecked, _searched.Samples) = (true, false, true);
                    ShowResults();
                    break;
                case "drive":
                    foreach (var file in _groups.SelectMany(group => group.Files).Where(file => file.Path.StartsWith(@"D:\"))) file.Online = true;
                    (_online, _unread) = (true, Copies(3, "1 file in Google Drive could not be compared yet and was left out", "{0} files in Google Drive could not be compared yet and were left out"));
                    ShowResults();
                    break;
                case "cloud":
                    CloudFiles.FoldersForTests = new[] { @"C:\Users\Alex\OneDrive" };
                    _unread = Copies(1240, "1 file is only in the cloud and was left out", "{0} files are only in the cloud and were left out");
                    ShowResults();
                    break;
                case "listed": case "searching": case "paused": case "queued": ShowSearching(what); break;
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
            _groups = _groups.Take(7).ToList();
            Marks = new CopyMarks(_searchTree, _groups);
            ShowLive();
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
            _progress.AllListed = how == "listed";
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
                if (how == "failed" && i % 9 == 3) plan[i].Problem = CopyStatus.Sentence("content changed since the search");
                else if (how == "no-bin" && i % 3 != 0)
                {
                    plan[i].Problem = CopyStatus.Sentence(ShellRecycle.NoBin);
                    run.NoBin.Add(plan[i].Copy);
                }
                else
                {
                    plan[i].Recycled = !links && !erased;
                    plan[i].Done = Words.Get(links ? "Hard link" : erased ? "Deleted permanently" : "Recycled");
                    if (links) run.Linked.Add(plan[i]);
                    else if (!erased) run.Recycled++;
                }
            NoteGone(run, _searchTree);
            ShowDone(run);
        }
    }
}
#endif
