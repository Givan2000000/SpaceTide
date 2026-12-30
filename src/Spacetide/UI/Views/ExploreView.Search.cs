using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Searching Explore: its box is the window's, at the top of the list (MainWindow.Search.cs).  What it finds takes the place of the folders, and is all
    // that the charts draw.  The folders and what was found are two sides of one list: going back to the folders leaves the
    // search in its box.
    public partial class ExploreView
    {
        SearchBox _find;
        SearchView _results;
        FigureBand _figures;
        Figure _found, _onDisk, _largest;
        ChartFiles _drawn = ChartFiles.All;   // what the charts draw
        long[] _drawnKinds;                   // ...and what each kind of file has of that, during a search
        bool _aside;        // the folders are looked at while something is searched for
        bool _choosing;     // a row of the results is being chosen

        /// <summary>The box of the window.</summary>
        internal SearchBox Find => _find ??= Main.SearchField;
        static MainWindow Main => (MainWindow)Application.Current.MainWindow;

        /// <summary>Something else is asked for.</summary>
        internal void SearchChanged()
        {
            _aside = _chartChose = false;
            if (_results == null && Asks) Results.Follow(AppState.I.ExploreRoot);   // (that searches too)
            else _results?.Typed();
            ShowPanes();
        }

        /// <summary>What the search found; made at the first search.</summary>
        internal SearchView Results
        {
            get
            {
                if (_results != null) return _results;
                _results = new SearchView(Main, this, Find) { Visibility = Visibility.Collapsed };
                RowOnChart.Follow(_results.List, row => row is SearchView.Row found ? found.Node : -1, PointAt);
                _results.FoundChanged += ShowFound;
                _results.Drawn = () => ChartsOnShow.Any(chart => ((UIElement)chart).IsVisible) ? S.Tree : null;
                _results.FoldersWanted += ShowFolders;
                _results.Chosen += Result_Chosen;
                ListPanes.Children.Add(_results);
                Heads.Children.Add(PageBar.Free(_results.Line));
                return _results;
            }
        }

        bool Asks => !string.IsNullOrWhiteSpace(Find.Text);

        /// <summary>The results have the place of the folders.</summary>
        internal bool Searching => _results != null && !_aside && S.Tree != null && Asks;

        void FollowSearch()
        {
            if (!IsVisible || _results == null && (S.Tree == null || !Asks)) return;
            bool made = _results == null;   // (a page made anew, with the words still in the box)
            Results.Follow(AppState.I.ExploreRoot);
            if (made) ShowPanes();
        }

        // ------------------------------------------------------------------ the folders or what was found

        void ShowPanes()
        {
            if (_results == null) return;
            bool searching = Searching;
            _results.Visibility = searching ? Visibility.Visible : Visibility.Collapsed;
            _results.Line.Visibility = _results.Visibility;
            FolderPane.Visibility = FolderHead.Visibility = searching ? Visibility.Collapsed : Visibility.Visible;
            AllMatches.Visibility = searching ? Visibility.Visible : Visibility.Collapsed;
            if (searching != _searched)
            {
                _searched = searching;
                ApplyPaneLayout();
                if (!searching)   // what was chosen among the results is found in the folders
                {
                    if (S.Tree is FileTree tree && S.Selected >= 0) KeepOnChart(tree, S.Selected);
                    SyncList(folderChanged: true);
                }
            }
            ShowFound();
            MarkChosen();
            UpdateFullInfo();
        }

        bool _searched;
        bool _chartChose;   // while searching: what is chosen was chosen in a chart, not in the results
        bool _renewing;     // the list is made anew, and what is chosen with it

        /// <summary>Back to the folders, with what is chosen marked in them.</summary>
        internal void ShowFolders()
        {
            if (!Searching) return;
            _aside = true;
            ShowPanes();
            if (AppState.I.Selected != S.Selected) Main.Toast(Words.Get("Search also finds what the filters of Disk usage leave out."));
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                (TreeList.ItemContainerGenerator.ContainerFromItem(TreeList.SelectedItem) as ListViewItem ?? (UIElement)TreeList).Focus()));
        }

        internal bool ShowFoundAgain()
        {
            if (!_aside || !Asks) return false;
            _aside = false;
            ShowPanes();
            return true;
        }

        void BackToFound_Click(object sender, RoutedEventArgs e) => ShowFoundAgain();
        void AllMatches_Click(object sender, RoutedEventArgs e) => _results?.OfferAll(AllMatches);

        // one result is what the charts and the strip are about; several are only counted
        void Result_Chosen()
        {
            if (!Searching) return;
            if (_results.List.PickedCount == 1 && _results.PickedNodes() is { Count: 1 } nodes)
            {
                _choosing = true;
                S.Select(nodes[0]);
                _choosing = false;
            }
            MarkChosen();
            UpdateFullInfo();
        }

        // ------------------------------------------------------------------ what was found, in the charts and in numbers

        static readonly System.Collections.BitArray NoneLit = new System.Collections.BitArray(0);

        IEnumerable<IFolderChart> ChartsOnShow => _panels.Select(panel => panel.Chart).Prepend(_charts[(int)_kind]);

        void ShowFound()
        {
            bool searching = Searching;
            var found = searching ? _results.Everything : null;
            BackToFound.Visibility = _aside && _results.Any ? Visibility.Visible : Visibility.Collapsed;
            BackToFound.Content = _results.FoundText;
            AllMatches.IsEnabled = searching && _results.Any;
            // (while the next answer is still being counted the last one stays, rather than all of it flashing up between two keys)
            if (searching && _results.Any && found == null) return;
            if (searching) UpdateFullInfo();
            var lit = found?.Lit ?? (searching && _results.Answered ? NoneLit : null);   // (nothing found: nothing is drawn)
            if (_drawn.Found != lit || !_drawn.Fits(_results.Tree))
            {
                _drawn.LetGo();
                _drawn = lit == null ? ChartFiles.All : new ChartFiles(_results.Tree, lit, found?.InFolders);
                _drawnKinds = found?.Kinds;
                if (found != null) found.InFolders = null;   // (large: the charts let it go after some seconds)
                if (S.Tree != null) RedrawCharts();
            }
            if (searching) ShowFigures(found);
            PlaceFigures();
        }

        void ShowFigures(SearchView.Found found)
        {
            if (_figures == null)
            {
                _figures = new FigureBand(_found = new Figure(Words.Get("Found")), _onDisk = new Figure(Words.Get("On disk")), _largest = new Figure(Words.Get("Largest")));
                ChartHead.Children.Insert(0, _figures);
            }
            var t = _results.Tree;
            _onDisk.Caption = Words.Get(t?.Metric == SizeMetric.Logical ? "Size" : "On disk");
            if (found == null)
            {
                _found.Show(_results.Answered ? "0" : Format.Unknown);
                _onDisk.Show(Format.Unknown);
                _largest.Show(Format.Unknown);
                foreach (var figure in new[] { _found, _onDisk, _largest }) figure.Picture.Clear();
                return;
            }
            var kinds = Enumerable.Range(0, found.Kinds.Length).Where(kind => found.Kinds[kind] > 0).OrderByDescending(kind => found.Kinds[kind]).ToArray();
            _found.Show((found.Files + found.Folders).ToString("N0"), found.Folders == 0 ? ToolList.Count(found.Files, "file", "files")
                : found.Files == 0 ? ToolList.Count(found.Folders, "folder", "folders")
                : ToolList.Count(found.Files, "file", "files") + ", " + ToolList.Count(found.Folders, "folder", "folders"),
                tip: string.Join("\n", kinds.Select(kind => Words.Get(FileTypes.ShortName((FileCategory)kind)) + ": " + Format.Bytes(found.Kinds[kind]))));
            if (kinds.Length > 1) _found.Picture.Parts(kinds.Select(kind => (double)found.Kinds[kind]).ToArray(), kinds.Select(kind => Visuals.CategoryBrush((FileCategory)kind)).ToArray());
            else _found.Picture.Clear();
            int folder = AppState.I.ExploreRoot;
            double all = folder >= 0 && folder < t.Count ? t.MetricOf(folder) : 0, share = all > 0 ? Math.Min(1, found.Bytes / all) : 0;
            string where = folder < 0 ? "" : folder == t.Root && t.IsSet ? Words.Get("all locations") : ShortName(t.GetPath(folder));
            _onDisk.Show(Format.Bytes(found.Bytes), string.Format(Words.Get("{0} of {1}"), Format.Percent(share), where));
            _onDisk.Picture.Ring(share);
            _largest.Show(Format.Bytes(t.MetricOf(found.Largest)), t.GetName(found.Largest), tip: t.GetPath(found.Largest));
            // (how fast the files get smaller: one that stands out, or many alike)
            if (t.IsDir(found.Largest)) _largest.Picture.Clear();
            else _largest.Picture.Bars(Array.FindAll(found.Top, bytes => bytes > 0).Select(bytes => (double)bytes).ToArray(), 0, Visuals.CategoryBrush(FileTypes.Of(t, found.Largest)));
        }

        /// <summary>The numbers stand over the charts where these keep enough room.</summary>
        void PlaceFigures()
        {
            if (_figures == null) return;
            var wanted = Searching && _room == ChartRoom.Page && ChartCard.ActualHeight >= (Settings.Current.ChartStacked ? 460 : 320) ? Visibility.Visible : Visibility.Collapsed;
            if (_figures.Visibility != wanted) _figures.Visibility = wanted;
        }

        void DetachSearch()
        {
            _results?.Detach();
        }

        /// <summary>The folder on screen, where it is one.</summary>
        internal string FolderPath => S.Tree == null || S.ExploreRoot < 0 || S.Tree.IsSet && S.ExploreRoot == S.Tree.Root ? null : S.Tree.GetPath(S.ExploreRoot);

#if TESTS
        internal System.Threading.Tasks.Task CountedForTest => _results?.GatheringForTest ?? System.Threading.Tasks.Task.CompletedTask;

        /// <summary>Searches at once, as for a picture: "*.mp4", or a regular expression.</summary>
        internal void SearchNow(string words, bool regex = false)
        {
            Find.RegexEnabled = regex;
            Find.Text = words;
            _ = Results;
            Results.Follow(AppState.I.ExploreRoot);
            Results.SearchNow();
            ShowPanes();
        }
#endif
    }
}
