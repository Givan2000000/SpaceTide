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
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>Where a search in a panel looks.</summary>
    internal enum SearchPlace { Here, Folder, Drive, Pc }

    /// <summary>A search that a tab shows the results of.</summary>
    internal sealed class Sought
    {
        internal string Words;
        internal bool Regex;
        internal SearchPlace In;
        internal string Key;        // the column it is sorted by; null: the best match first
        internal bool Descending;
    }

    // The search: what is found in the folder on show, on its drive or on this PC takes the place of the files in the list, at every
    // depth, and everything the page does with files works there too.  Up, Escape or an empty box ends it, and Back returns to it
    // from a folder that was opened out of it.
    internal partial class FilePanel : IFindStatus
    {
        static int _groups;

        readonly SearchBox _search;
        readonly TypingPace _pace = new TypingPace(300);
        readonly GridViewColumn _where;
        readonly DataTemplate _nameCell, _foundCell;

        Picker _places;
        bool _setting;           // the box gets the words of the tab
        bool _atRoot;            // a recursive search at the root is already a search of the drive
        SearchPlace _place;      // where the next words are looked for
        Sought _foundFor;        // whose results are listed
        List<PlaceFinder.Found> _found = new List<PlaceFinder.Found>();
        List<string> _unscanned; // the places of that search no scan had
        int _total;              // what there is of it, also what is not listed
        bool _typed, _looking;   // (looking: nothing is known yet)
        string _said;
        Action _stops;
        readonly DispatcherTimer _settle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        /// <summary>Its tab shows what a search found.</summary>
        internal bool Finds => Tab.For != null;
        /// <summary>What is listed are files and folders, in a folder or found, and not the drives.</summary>
        internal bool HoldsFiles => _all is { Places: false } && !_problem;
        /// <summary>The folder on show can be searched: what is in an archive or on a server is only listed.</summary>
        internal bool Searchable => FarFolder.FileOf(Folder) == null;
        internal SearchBox SearchField => _search;
        /// <summary>The search box is over the list.</summary>
        internal bool Searches => Top.Box == _search;
        /// <summary>What was searched, for the head of a list on paper.</summary>
        string ListName => _all?.Found == true ? Words.Get("Search results") : NameOf(Folder);

        string Root => Folder == null ? null : Above().LastOrDefault() ?? Folder;

        /// <summary>The button over the list filters it: the filter is open, or the folder can only be listed.</summary>
        bool Filters => Top.Box == _names || !Searchable;
        bool? _filters;     // what the button shows

        void Search_Click(object sender, RoutedEventArgs e)
        {
            if (Filters) Filter(Top.Box != _names);
            else Search(!Searches);
        }

        void ShowBoxButton()
        {
            SearchButton.SetResourceReference(ForegroundProperty, Top.Box != null ? "Accent" : "Text2");
            if (_filters == Filters) return;
            _filters = Filters;
            SearchButton.Content = V.SignOn(SearchButton, Filters ? "IcFilter" : "IcSearch", 14);
            SearchButton.ToolTip = Filters ? Words.Get("Filter by name") : Words.Get("Search file and folder names") + Words.Keyed(" (Ctrl+F)");
        }

        /// <summary>The box that searches, over the list, or the folder again.</summary>
        internal void Search(bool open)
        {
            if (open)
            {
                if (!Searchable) return;
                ClearFilters();
                if (!Searches && !Finds) _place = Folder == null ? SearchPlace.Pc : Root == Folder ? SearchPlace.Drive : SearchPlace.Folder;
                PutBox(_search);
                _search.Focus();
                _search.SelectAll();
                _main.RequestStart(_search);
                return;
            }
            bool keys = _search.IsKeyboardFocusWithin;
            _search.Text = "";
            Unfind();
            PutBox(null);
            if (keys) ToList();
        }

        /// <summary>The one box over the list: the search, the filter or none.</summary>
        void PutBox(SearchBox box)
        {
            Top.Box = box;
            ShowPlaces();
            Top.InvalidateMeasure();
            ShowBoxButton();
        }

        // The box says what it searches, and the menu beside it has the other places.  This PC has only itself.
        void ShowPlaces()
        {
            if (!Searches) { Top.Aside = Top.Box == _names ? ColorButton() : null; return; }
            string root = Root;
            bool drives = root != null && root == Folder;
            if (root == null) _place = SearchPlace.Pc;
            else if (drives && _place == SearchPlace.Folder) _place = SearchPlace.Drive;
            _search.Tag = SearchBox.SearchOf(NameOf(_place is SearchPlace.Here or SearchPlace.Folder ? Folder : _place == SearchPlace.Drive ? root : null));
            if (root == null || Top.ActualWidth is > 0 and < 280) { Top.Aside = null; return; }
            if (_places == null || _atRoot != drives)
            {
                var places = new List<(string, SearchPlace)> { (Words.Get("This folder only"), SearchPlace.Here) };
                if (!drives) places.Add((Words.Get("Folder and subfolders"), SearchPlace.Folder));
                places.Add((Words.Get("This drive"), SearchPlace.Drive));
                places.Add((Words.Get("This PC"), SearchPlace.Pc));
                _atRoot = drives;
                _places = Picker.Of(null, "SearchPlace" + ++_groups, _place, LookIn, places.ToArray());
                System.Windows.Automation.AutomationProperties.SetName(_places, Words.Get("Location"));
            }
            else _places.Choices[(int)_place - (drives && _place != SearchPlace.Here ? 1 : 0)].IsChecked = true;
            _places.ValueUpTo(Math.Max(76, Top.ActualWidth - 210));
            Top.Aside = _places;
        }

        /// <summary>Looks for the same words in another place.</summary>
        void LookIn(SearchPlace place)
        {
            if (_place == place) return;
            _place = place;
            ShowPlaces();
            if (Finds) SearchTyped();
            _search.Focus();
        }

        void SearchTyped()
        {
            _settle.Stop();
            var (tab, was) = (Tab, Tab.For);
            if (_search.Text.Trim().Length == 0) { Unfind(); return; }
            if (was != null && was.Words == _search.Text && was.Regex == _search.RegexEnabled && was.In == _place) return;
            if (was == null) tab.Leave(Focused?.Key);   // (Back: the folder as it was)
            tab.For = new Sought { Words = _search.Text, Regex = _search.RegexEnabled, In = _place, Key = was?.Key, Descending = was?.Descending == true };
            _typed = true;
            if (was == null)
            {
                _sort.Set(null, false);
                ShowSteps();
            }
            _ = Fill();
            if (was == null) Moved?.Invoke(this);
        }

        /// <summary>The search is over: the folder it was begun in, as it was.  The box stays for other words.</summary>
        void Unfind()
        {
            var tab = Tab;
            if (tab.For == null) return;
            tab.For = null;
            tab.At = null;
            if (tab.Back.Count > 0 && tab.Back[tab.Back.Count - 1] is var last && last.For == null && Same(last.Path, tab.Path))
            {
                tab.At = last.At;
                tab.Back.RemoveAt(tab.Back.Count - 1);
            }
            if (_all?.Found == true) ClearRows(false);
            ShowSteps();
            ShowView();
            _sort.Set(Sorting.Key, Sorting.Descending);
            _ = Fill();
            Moved?.Invoke(this);
        }

        /// <summary>The boxes as the tab on show has them.</summary>
        void ShowSought()
        {
            bool keys = Top.Box?.IsKeyboardFocusWithin == true;
            ClearFilters();
            _setting = true;
            if (Tab.For is { } sought) (_place, _search.RegexEnabled, _search.Text) = (sought.In, sought.Regex, sought.Words);
            else _search.Text = "";
            _setting = false;
            PutBox(Finds ? _search : null);
            if (keys) ToList();
        }

        /// <summary>The words go to the searches that are kept, once something found by them is used or they stand for a moment.</summary>
        void KeepWords()
        {
            if (Tab.For is { } sought) RecentSearches.Add(sought.Regex ? "/" + sought.Words + "/" : sought.Words);
        }

        // On a thread of its own: a drive that sleeps takes its time to say what it is.
        static string[] PlacesOf(string folder, string root, SearchPlace place) =>
            place is SearchPlace.Here or SearchPlace.Folder && folder != null ? new[] { folder } : place == SearchPlace.Drive && root != null ? new[] { root } : FolderContents.Roots();

        /// <summary>Lists what the search of this tab finds: from the scans there are at once, and from what no scan has as it is found.</summary>
        /// <param name="read">False for another order of what was found.</param>
        async Task Find(Sought sought, bool read)
        {
            _later.Stop();
            if (!_live) { _old = true; return; }
            bool again = _all is { Found: true } && _listed == Tab && _foundFor == sought;
            if (!read && again && _total <= PlaceFinder.Most) { ListFound(true, sorted: true); return; }
            _reading?.Cancel();
            StopCounting();
            LetGo();
            _old = false;
            if (!again) _notice = null;
            _stops = null;
            bool typed = _typed;
            _typed = false;
            using var stop = _reading = new CancellationTokenSource();
            var (tab, token, query) = (Tab, stop.Token, _search.ReadQuery());
            string folder = tab.Path, root = Root;
            bool direct = sought.In == SearchPlace.Here;
            string within = direct || sought.In == SearchPlace.Folder ? folder : sought.In == SearchPlace.Drive ? root : null;
            ActiveFilters.ShowNone();
            SearchTime.Search(null);
            _matchSummary = null;
            _completeList = false;
            _looking = true;
            using (Loading.Begin(_page, Words.Get("Finding matching items…"), report: false, delayBar: true))
                try
                {
                    if (_search.PatternProblem != null || query.IsEmpty)
                    {
                        (_found, _total, _said, _unscanned, _looking) = (new List<PlaceFinder.Found>(), 0, "", null, false);
                        Take(false);
                        return;
                    }
                    if (typed) await _pace.Pause(token);
                    var places = direct ? new[] { folder } : await Task.Run(() => PlacesOf(folder, root, sought.In), token);
                    // (what a saved scan has is there at once; it is looked through again when it is up to date)
                    if (!direct) await PlaceFinder.OpenSaved(places, () => { if (_live && Tab.For == sought) _ = Fill(); });
                    token.ThrowIfCancellationRequested();
                    var finder = new PlaceFinder(places, query, NameSearch.Kind.All, directOnly: direct);
                    // Asked once more, a list that takes long to be found stays until all of it is.
                    bool whole = again && finder.Unscanned.Count > 0;
                    if (sought.In is SearchPlace.Drive or SearchPlace.Pc && finder.Unscanned.Count > 0) ScanSoon(finder.Unscanned.ToArray(), token);
                    var found = new List<PlaceFinder.Found>();
                    await finder.List(sought.Key, sought.Descending, this, _pace, (more, first) =>
                    {
                        foreach (var one in more) one.Tree = null;   // (a list does not keep a scan)
                        found.AddRange(more);
                        (_found, _total, _unscanned) = (whole ? _found : found, finder.Total, direct ? null : finder.Unscanned);
                        if (!whole) Take(again || !first);
                    }, stop, brief: true);
                    token.ThrowIfCancellationRequested();
                    if (_reading != stop || Tab.For != sought) return;
                    _completeList = finder.Total < PlaceFinder.Most && finder.Dated.Length == 0;
                    _looking = false;
                    _found = found;
                    if (found.Count > 0 && Tab.For == sought) _settle.Start();
                    if (whole) Take(true);
                    else if (_shown.Length == 0) SayNothing();
                    FileSearch.ShowQuery(_search, ActiveFilters, words => _search.Text = words, SearchTime, finder.Elapsed);
                    ShowFound();
                }
                catch (OperationCanceledException)
                {
                    if (_reading == stop && _stopped) SayNothing();
                }
                finally
                {
                    if (_reading == stop) (_reading, _looking) = (null, false);
                }

            void Take(bool more)
            {
                _query = query;
                _within = within;
                ListFound(more);
                _foundFor = sought;
            }
        }
        NameSearch.Query _query;
        string _within;
        bool _stopped;

        /// <summary>Lists what was found so far.</summary>
        /// <param name="more">It is the list of the same words: what was picked stays picked, and the list where it is.</param>
        void ListFound(bool more, bool sorted = false)
        {
            var sought = Tab.For;
            var (before, listed) = (_all, _shown);
            (_all, _listed, _problem, _free, _coming, _leaving) = (new FolderContents(Folder, _found, _query, _within), Tab, false, -1, null, more ? _leaving : null);
            _order = _all.Order(sought.Key, sought.Descending, CancellationToken.None);
            _listedSort = (sought.Key, sought.Descending);
            Choose();
            ShowColumnsOf(true);
            ShowView();
            if (more && before?.Found == true) { ListAgain(before, listed, sorted); return; }
            int item = Tab.At == null ? -1 : _all.Find(Tab.At), place = item < 0 ? -1 : Array.IndexOf(_shown, item);
            List(place, place, place < 0 ? new int[0] : new[] { place }, false, place < 0 ? 0 : null);
            if (place >= 0) Tab.At = null;
        }

        // What was found says where it is, and shows in its name what fits.
        void ShowColumnsOf(bool found)
        {
            if (_widths.Extra != null == found) return;
            NameColumn.CellTemplate = found ? _foundCell : _nameCell;
            _widths.ShowExtra(found ? _where : null, SizeColumn, 170);
            None.Sign = Visuals.Icon(found ? "IcSearch" : "IcFolderOpen");
        }

        void SayNothing()
        {
            if (_all?.Found != true || _shown.Length > 0) return;
            if ((_colors != 0 || _names.Text.Length > 0) && _found.Count > 0) { None.Show(true, _names.PatternProblem); return; }
            if (_search.PatternProblem is { } problem) { None.Show(true, problem); return; }
            if (_looking && !_stopped) { None.Say(Words.Get("Finding matching items…")); return; }
            // (what is not in the folder may be beside it)
            SearchPlace? wider = Root == null || _place == SearchPlace.Pc ? null : _place + 1;
            if (wider == SearchPlace.Folder && Root == Folder) wider = SearchPlace.Drive;
            None.Say(Words.Get("No file or folder in this location matches your search."), null,
                wider == SearchPlace.Folder ? Words.Get("Include subfolders") : wider is { } next ? string.Format(Words.Get("Search {0}"), NameOf(next == SearchPlace.Drive ? Root : null)) : null,
                () => { if (wider is { } place) LookIn(place); });
        }

        // ------------------------------------------------------------------ the line under the list, while something is looked for

        string IFindStatus.Text { set => SayFound(value, null); }
        void IFindStatus.Say(string text, Action stops) => SayFound(text, stops);

        void SayFound(string text, Action stops)
        {
            (_said, _stops, _stopped) = (text, stops, false);
            ShowFound();
        }

        string _matchSummary;
        bool _completeList;

        void ShowFound()
        {
            StopNow.Visibility = _all?.Found == true && _stops != null ? Visibility.Visible : Visibility.Collapsed;
            bool summary = _all?.Found == true && _notice == null && Files.PickedCount == 0;
            if (ActiveFilters.Visibility == Visibility.Visible && _all?.Found == true)
                ActiveFilters.Say(ToolList.Count(_shown.Length, "item", "items"), _search.PatternNotice);
            if (summary) Status.Text = _completeList && _matchSummary != null ? _matchSummary : _said ?? "";
        }

        void Stop_Click(object sender, RoutedEventArgs e)
        {
            var stops = _stops;
            stops?.Invoke();
            _stopped = true;
            _looking = false;
            SayNothing();
        }

        // ------------------------------------------------------------------ what changes while the results are listed

        /// <summary>A drive that is searched and that no scan has is scanned behind it: the next words are found at once, and Disk usage has the
        /// scan as well.  Not for the first letters of a word.</summary>
        async void ScanSoon(string[] places, CancellationToken token)
        {
            try { await Task.Delay(600, token); }
            catch (OperationCanceledException) { return; }
            if (!token.IsCancellationRequested) _main.ScanForSearch(places);
        }

        /// <summary>The scans this search looked through take in what changed on the drive since.</summary>
        async Task RenewScans()
        {
            var (sought, root) = (Tab.For, Root);
            if (sought.In == SearchPlace.Here) return;
            string folder = Folder;
            foreach (string place in await Task.Run(() => PlacesOf(folder, root, sought.In)))
                if (PlaceFinder.Held(place).Tree is { } tree && _main.CanUpdate(tree)) await PlaceFinder.Renewed(tree, _main.UpdateScan);
        }

        /// <summary>A scan has come that has a place which was gone through folder by folder.</summary>
        bool FoundMore => _unscanned?.Exists(place => PlaceFinder.Held(place).Tree != null) == true;

        /// <summary>Takes out of the results what is there no more.</summary>
        async void DropGone(IReadOnlyCollection<string> changed)
        {
            var found = _found;
            if (_all?.Found != true || found.Count == 0) return;
            var of = new HashSet<string>(changed.Select(path => path.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            var paths = found.ConvertAll(one => one.Path);
            var gone = await Task.Run(() => new HashSet<string>(paths.Where(path => IsUnder(path, of) && !Directory.Exists(Organizer.Long(path)) && !File.Exists(Organizer.Long(path)))));
            if (gone.Count == 0 || _found != found || _all?.Found != true) return;
            int count = found.RemoveAll(one => gone.Contains(one.Path));
            _total -= count;
            if (_reading == null && _total <= PlaceFinder.Most) _said = string.Format(Words.Get("{0} found"), _total.ToString("N0"));
            ListFound(true);
        }

        static bool IsUnder(string path, HashSet<string> places)
        {
            for (; path != null; path = FolderContents.ParentOf(path))
                if (places.Contains(path.TrimEnd('\\'))) return true;
            return false;
        }

        /// <summary>One of the results has another name now.</summary>
        internal void Renamed(string path, string name)
        {
            if (_all?.Found != true || _found.Find(one => one.Path == path) is not { } item) { GoTo(name); return; }
            string to = FileTree.Join(FileTree.FolderOf(path), name);
            foreach (var one in _found)
                if (one == item) (one.Path, one.Name) = (to, name);
                else if (one.Path.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase)) one.Path = to + one.Path.Substring(path.Length);
            int at = _found.IndexOf(item);
            ListFound(true);
            int place = Array.IndexOf(_shown, at);
            if (place >= 0) Files.Pick(place, place);
        }

#if TESTS
        internal SearchPlace PlaceForTest { get => _place; set => LookIn(value); }
        internal Picker PlacesForTest => _places;
        internal bool LooksForTest => _reading != null;
        internal NoMatches NoneForTest => None;
        internal Button StopForTest => StopNow;
#endif
    }
}
