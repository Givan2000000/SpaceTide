using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The tab Folders: folders that hold the same files, worked out from the sets when it is opened, and two of them side by side.
    public partial class DuplicatesView
    {
        List<DuplicateGroup> _found = new List<DuplicateGroup>();   // every set the search found, those taken off the list too
        SimilarFolders _similar;
        List<SimilarFolders.Set> _sets;                             // null until they are worked out
        readonly HashSet<(int, int)> _offList = new HashSet<(int, int)>();   // the folders of the first pair of each set taken off the list
        readonly HashSet<FolderMatch> _later = new HashSet<FolderMatch>();   // read again or checked since the search, which knows less of them
        CancellationTokenSource _folding;
        TimeSpan _foldTook;
        string _foldProblem;
        FolderSets _folderList;
        FolderPictures _pictures;
        FolderCompare _compare;
        string _listFilter = "";   // what was typed for the lists, while two folders are compared

        bool OnFolders => FoldersTab.IsChecked == true;
        bool Comparing => CompareRow.Visibility == Visibility.Visible;

        void SetUpFolders()
        {
            if (_folderList != null) return;
            _folderList = new FolderSets();
            _folderList.Picked += () => { if (OnFolders) ShowChosenFolders(); };
            _folderList.Opened += OpenCompare;
            _folderList.PercentChanged += () => { _sets = null; ShowState(); };
            _folderList.Removed += set =>
            {
                _offList.Add(Pair(set));
                _sets.Remove(set);
                ListFolders();
                ShowState();
            };
            _folderList.Keep += (set, folder) => KeepFolders(new[] { set }, s => folder);
            FolderHost.Content = _folderList;
            foreach (int percent in FolderSets.Choices)
            {
                var choice = new RadioButton
                {
                    GroupName = "dupes-alike", IsChecked = percent == _folderList.Percent,
                    Content = percent == 100 ? FolderSets.Share(percent) : string.Format(Words.Get("{0} or more"), FolderSets.Share(percent)),
                };
                choice.Checked += (s, e) => _folderList.Ask(percent);
                Alike.Choices.Add(choice);
            }
            Alike.ToolTip = Words.Get("Choose how much of two folders has to be the same for them to be listed") + "\n" +
                Words.Get("Alike is how much of the two folders is the same, by size. A file that is in both counts once.");
            FilterBox.LeadsTo(_folderList.List);
            _pictures = new FolderPictures(() => Panes.SideOpen = false);
            Sides.Children.Add(_pictures);
            FolderKinds.Ready += KindsReady;
        }

        // the colours of the folders in the list are known a moment after it is shown
        void KindsReady(FileTree tree) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (tree != _searchTree || _sets == null) return;
            _folderList.Fill();
            if (Comparing) _compare.ShowHeads();
        }));

        static (int, int) Pair(SimilarFolders.Set set) => (Math.Min(set.Pairs[0].Left, set.Pairs[0].Right), Math.Max(set.Pairs[0].Left, set.Pairs[0].Right));

        /// <summary>The sets or their files are others now: the folders are worked out again when they are looked at.</summary>
        void ForgetFolders()
        {
            _folding?.Cancel();
            _folding = null;
            (_similar, _sets, _foldProblem) = (null, null, null);
            CloseCompare();
            _folderList?.Show(null, new List<SimilarFolders.Set>(), null);
        }

        async Task FindFolders()
        {
            _folding?.Cancel();
            var stop = _folding = new CancellationTokenSource();
            var (tree, groups, known, percent) = (_searchTree, _found, _similar, _folderList.Percent);
            var roots = _places.Select(place => place.Node).ToArray();
            long least = _searched.Least;
            var clock = Stopwatch.StartNew();
            using var working = Loading.Begin(this, Words.Get("Comparing folders…"), report: false, delayBar: true);
            try
            {
                if (known == null) await ReadLater(stop.Token);
                if (_folding != stop) return;
                var later = _later.ToArray();
                var (found, sets) = await Task.Run(() =>
                {
                    var similar = known ?? new SimilarFolders(tree, roots, groups, least, stop.Token);
                    foreach (var match in later) similar.Take(match);
                    return (similar, similar.List(percent, stop.Token));
                });
                if (_folding != stop) return;
                (_similar, _sets, _foldTook) = (found, sets, clock.Elapsed);
                _sets.RemoveAll(set => _offList.Contains(Pair(set)));
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                if (_folding != stop) return;
                (_sets, _foldProblem) = (new List<SimilarFolders.Set>(), ex.Message);
            }
            _folding = null;
            ListFolders();
            ShowState();
        }

        void ListFolders() => _folderList.Show(_similar, _sets, Typed);

        /// <summary>What the tab Folders shows, for whatever the page is doing.</summary>
        void ShowFolders()
        {
            if (_groups.Count == 0 || Searching) return;
            if (_sets == null && _folding == null) _ = FindFolders();
            if (_sets == null) _folderList.Say(Words.Get("Comparing folders…"), "");
            else if (_sets.Count == 0) _folderList.Say(Words.Get("No folders are this much alike"), _foldProblem ?? Words.Get("Choose a lower share above. The files themselves are listed under Files."));
            else _folderList.ShowList();
            ShowChosenFolders();
        }

        void ShowFoldersHead()
        {
            bool found = _sets?.Count > 0;
            int count = _sets?.Count ?? 0;
            BackToList.Visibility = DoneTitle.Visibility = Visibility.Collapsed;
            Tabs.Visibility = ShowOptions.Visibility = Alike.Visibility = Visibility.Visible;
            ResultSummary.Text = !found ? ""   // (the list says why)
                : string.Format(Words.Get(count == 1 ? "1 set, {1} folders, {2} in extra copies" : "{0} sets, {1} folders, {2} in extra copies"), count.ToString("N0"),
                    _sets.Sum(set => set.Folders.Count()).ToString("N0"), Format.Bytes(_sets.Sum(set => set.Frees)));
            Spent.Show(found ? _foldTook : (TimeSpan?)null);
            SourceNote.Text = found ? _unread ?? "" : "";
            SelectTools.Visibility = ColumnsButton.Visibility = ClearList.Visibility = Visibility.Visible;
            SelectTools.IsEnabled = found;
            ClearList.IsEnabled = true;
        }

        /// <summary>The two chosen folders beside the list and in the strip.  Their files are looked up when they are chosen.</summary>
        async void ShowChosenFolders()
        {
            var match = _sets == null || _folderList.Shown == 0 ? null : _folderList.Match;
            FolderCompare.Say(FoldersSame, match);
            FolderCheck.Visibility = match?.Unread > 0 ? Visibility.Visible : Visibility.Collapsed;
            CompareBtn.IsEnabled = match != null;
            if (match?.Lines == 0) await ReadLines(match);
            if (_folderList.Match != match && match != null || !Panes.SideShown) return;
            _pictures.Show(_searchTree, match);
        }

        async Task ReadLines(FolderMatch match)
        {
            var similar = _similar;
            var lines = await Task.Run(() => FolderMatch.Of(similar, match.Left, match.Right, files: true));
            if (match.Lines == 0) match.TakeLines(lines);
        }

        // ------------------------------------------------------------------ marks

        /// <summary>Marks the same files in the folders that do not stay, and shows them under Files, where they are deleted.</summary>
        void KeepFolders(IEnumerable<SimilarFolders.Set> sets, Func<SimilarFolders.Set, int> stays)
        {
            var kept = new Dictionary<int, int>();   // a folder, and the one of its set that stays
            foreach (var set in sets)
                if (stays(set) is int folder && folder >= 0)
                    foreach (int other in set.Folders) kept[other] = folder;
            int marked = 0;
            bool changed = false;
            foreach (var group in _groups) changed |= Marks.KeepFolders(group, kept, ref marked, _similar.Links);
            if (marked == 0)
            {
                if (changed) MarksChanged();
                _main.Toast(Words.Get("There is nothing to mark in these folders. Program files and files too small for the search are not marked."));
                return;
            }
            FilesTab.IsChecked = true;
            MarksChanged();
            _main.Toast(Copies(marked, "1 copy marked", "{0} copies marked"), kind: NoteKind.Done);
        }

        void AddFolderMarks(PageMenu items)
        {
            var set = _folderList.Set;
            if (set != null) _folderList.AddKeep(items, set);
            items.Line();
            items.Heading(_sets.Count == 1 ? Words.Get("Keep in the one set") : string.Format(Words.Get("Keep in all {0} sets"), _sets.Count.ToString("N0")));
            items.Add(Words.Get("The folder with the shortest path"), () => KeepFolders(_sets, Shortest));
            var ranks = _sets.SelectMany(s => s.Folders).Select(Rank).Distinct().Count();
            items.Add(Words.Get("The folder on the fastest drive"), () => KeepFolders(_sets, s => Shortest(s.Folders.Where(f => Rank(f) == s.Folders.Min(Rank)))), enabled: ranks > 1);
            items.Add(Words.Get("In a folder you choose…"), () =>
            {
                string chosen = FolderPicker.Pick(Window.GetWindow(this), Words.Get("Keep the copies in this folder"));
                if (chosen != null) KeepFolders(_sets, s => Shortest(s.Folders.Where(f => ScanSet.Contains(chosen, _searchTree.GetPath(f)))));
            });
        }

        int Rank(int folder) => Marks.DriveOf(_searchTree.GetPath(folder)).Rank;
        int Shortest(SimilarFolders.Set set) => Shortest(set.Folders);
        int Shortest(IEnumerable<int> folders) => folders.OrderBy(f => _searchTree.GetPath(f).Length).DefaultIfEmpty(-1).First();

        // ------------------------------------------------------------------ two folders side by side

        void Compare_Click(object sender, RoutedEventArgs e) => OpenCompare();

        async void OpenCompare()
        {
            if (_folderList.Match is FolderMatch match) await Compare(match);
        }

        async Task Compare(FolderMatch match)
        {
            var clock = Stopwatch.StartNew();
            if (match.Lines == 0) await ReadLines(match);
            if (_similar == null || !OnFolders) return;
            if (_compare == null) Page.Children.Add(_compare = new FolderCompare(this, _main, FilterBox));
            if (!Comparing)
            {
                _listFilter = FilterBox.Text;
                FilterBox.Text = "";
            }
            _compare.Visibility = CompareRow.Visibility = Visibility.Visible;
            Main.Visibility = FindRow.Visibility = FindTools.Visibility = Visibility.Collapsed;
            Bar.Top = _compare.Top;
            BoxAnswers();
            _main.UpdateNavigation();
            _compare.Show(_searchTree, match, clock.Elapsed);
        }

        void BackToFolders_Click(object sender, RoutedEventArgs e)
        {
            CloseCompare();
            _folderList.Fill();   // (what was checked or swapped there)
            ShowState();
        }

        void CloseCompare()
        {
            StopReading();
            if (!Comparing) return;
            _compare.Visibility = CompareRow.Visibility = Visibility.Collapsed;
            Main.Visibility = FindRow.Visibility = FindTools.Visibility = Visibility.Visible;
            FilterBox.Text = _listFilter;
            Bar.Top = ResultHeader;
            BoxAnswers();
            _main.UpdateNavigation();
        }

        // (one field for all the lists of the page: it goes to the one that is open)
        void BoxAnswers()
        {
            Bar.Top.Box = FilterBox;
            FilterBox.Answers = NameSearch.RowFacts.Size | NameSearch.RowFacts.Date | NameSearch.RowFacts.Path | (OnFolders && !Comparing ? 0 : NameSearch.RowFacts.Name);
            if (Comparing) FilterBox.ClearValue(ToolTipProperty);
            else FilterBox.ToolTip = Words.Get("Lists the sets with a copy whose path holds these words. Turn on .* for a regular expression.");
        }

        void ChangeFolders_Click(object sender, RoutedEventArgs e) => ButtonMenu.Toggle(ChangeFolders, FoldersMenu);

        ContextMenu FoldersMenu()
        {
            var menu = new ContextMenu();
            var items = new PageMenu(menu.Items);
            items.Add(Words.Get(MatchPicture.Side("Left folder…", "Right folder…")), () => _ = ChooseFolder(left: true), "IcFolderOpen");
            items.Add(Words.Get(MatchPicture.Side("Right folder…", "Left folder…")), () => _ = ChooseFolder(left: false), "IcFolderOpen");
            return menu;
        }

        /// <summary>Any folder in the locations searched: what is the same there is known already.</summary>
        async Task ChooseFolder(bool left)
        {
            var now = _compare.Match;
            string path = FolderPicker.Pick(Window.GetWindow(this), Words.Get(left != Reading.FromRight ? "Choose the left folder" : "Choose the right folder"), _searchTree.GetPath(left ? now.Left : now.Right));
            if (path == null || _similar == null) return;
            int folder = _searchTree.FindByPath(path), other = left ? now.Right : now.Left;
            if (folder < 0 || !_searchTree.IsDir(folder) || !_places.Any(place => ScanSet.Contains(place.Path, path)))
                _main.Toast(Words.Get("Choose a folder in the locations that were searched."));
            else if (_searchTree.IsAncestorOrSelf(folder, other) || _searchTree.IsAncestorOrSelf(other, folder))
                _main.Toast(Words.Get("Choose two folders of which none is inside the other."));
            else
            {
                var similar = _similar;
                var match = await Task.Run(() => FolderMatch.Of(similar, left ? folder : other, left ? other : folder, files: true));
                if (similar != _similar || !Comparing) return;
                await Compare(match);
                await ReadAgain(asked: false);   // (what was searched can be older than what was compared last)
            }
        }

        async void FolderCheck_Click(object sender, RoutedEventArgs e)
        {
            var match = _folderList.Match;
            if (match == null) return;
            if (match.Lines == 0) await ReadLines(match);
            await CheckContents(match, all: false);
            _folderList.Fill();
            ShowState();
        }

        /// <summary>Reads the same files of two folders and compares them byte for byte.  False when it was stopped.</summary>
        internal async Task<bool> CheckContents(FolderMatch match, bool all)
        {
            _readAfter = _reading != null;
            StopReading();
            _checking = true;
            using var stop = new CancellationTokenSource();
            string doing = Words.Get("Comparing the same files byte for byte…");
            int files = all ? match.Same : match.Unread, done = 0;
            var pause = new WorkPause();
            using var busy = _main.ShowBusy("dupes", doing, stop.Cancel, pause: pause);
            busy.Holds(FindRow, FindTools, CompareRow, FolderStrip, Lists, Tabs, ShowOptions, Alike, _compare);
            using (CopyView.Every(150, () => busy.Update(doing, Volatile.Read(ref done) / (double)Math.Max(1, files), string.Format(Words.Get("{0} of {1}"), Volatile.Read(ref done).ToString("N0"), files.ToString("N0")))))
                try
                {
                    int failed = await Task.Run(() => WorkPause.Run(pause, () => match.CheckContents(stop.Token, n => Volatile.Write(ref done, n), all)));
                    _later.Add(match);
                    if (failed > 0 && !all) _main.Toast(Copies(failed, "1 file could not be read", "{0} files could not be read"), kind: NoteKind.Problem);
                    return true;
                }
                catch (OperationCanceledException) { return false; }
                finally
                {
                    _checking = false;
                    if (_readAfter) _ = ReadAgain(asked: false);
                }
        }
    }
}
