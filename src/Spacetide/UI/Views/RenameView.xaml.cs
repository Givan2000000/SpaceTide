using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// Rename: new names for many files at once.
    /// <list type="bullet">
    /// <item>The files come from a folder, a file dialog, the clipboard (files copied in File Explorer), a drop - or
    /// from Search, Largest files and Explore, whose Rename sends them here.  Each folder is read once
    /// (<see cref="RenameList"/>). Only rules that need embedded details open files for preview.</item>
    /// <item>The rules beside the list run from the top (RenameView.Rules.cs).  Every key pressed in one
    /// works the whole list out again (<see cref="RenamePlan"/>) - at once for a few thousand files, on other
    /// threads for more, where a newer change overtakes the one being worked on.</item>
    /// <item>The list is one, however long: a row is made when it scrolls into view, and what changed in
    /// its name is compared then (<see cref="NameDiff"/>) - what goes struck out, what comes in green.</item>
    /// <item>Rename carries out exactly what is listed (<see cref="RenameRun"/>); the list then shows what was
    /// done, and Undo puts the names back.</item>
    /// </list>
    /// </summary>
    public partial class RenameView : UserControl, IActivatable, IDetachable, IPageBar, IPageMenu, IHoldsWork
    {
        // kept while the app runs: the page is built again when the window comes back from the notification area
        static readonly List<Rule> Rules = new List<Rule>();
        static ClashMode _clash = ClashMode.AddNumber;
        static bool _deep;

        readonly MainWindow _main;
        readonly GridColumns _columns;
        readonly HeaderSort _sort;
        readonly DispatcherTimer _progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        RenameList _list = RenameList.Empty;
        /// <summary>What the rows show.  Its own list is the one it was worked out for: after a run, the names before it.</summary>
        RenamePlan _shown;
        int _shownVersion;
        (int, FileDateStyle) _format = Settings.Current.Written;
        Task _lastChange = Task.FromResult(true);   // changes of the list happen one after the other, in the order asked for
        int _changing;
        bool _planning, _planAgain, _running, _tidyAfterPreview;
        TimeSpan _planned;              // how long the names took to work out
        string _planFailed;
        bool _scanStale;                // files were renamed: refresh before picking more names or leaving the page
        // the folders they were renamed in, so only their drives are read again (null: an earlier run's, wherever they are)
        HashSet<string> _staleFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CancellationTokenSource _planStop;
        bool _readingAll;
        string _reading, _readTip;      // what is being read inside the files for the preview, and how much of it is
        double _readShare;

        public PageBar Bar { get; }

        public RenameView(MainWindow main)
        {
            _main = main;
            InitializeComponent();
            NameFilter.Answers = NameSearch.RowFacts.File;
            FiltersBtn.Own = items => AddFilters(new PageMenu(items));
            UndoBtn.ToolTip += " (Ctrl+Z)";
            Bar = new PageBar { Start = AddBtn, Top = Top, Undo = () => UndoBtn };
            PathCopy.Keys(List, () => Picked().Select(_list.PathOf), files: true);
            ButtonMenu.Under(FoldersBtn, FoldersMenu);
            ButtonMenu.Under(ColumnsBtn, () => _columns.Menu());
            _columns = new GridColumns(List, "rename")
                .Add(NameColumn, "name", min: 150, max: 340, texts: () => Sample(i => _list.Name[i]), pad: 46)
                .Add(StateColumn, "state", min: 52, max: 170, texts: StateWords)
                .Add(NewColumn, "new", min: 160)
                .Add(KindColumn, "kind", min: 62, max: 95)
                .Add(ChangedColumn, "changed", min: 96, max: 212, texts: () => Sample(i => ModifiedText(_list.Modified[i])))
                .Add(FolderColumn, "folder", min: 120, max: 320, texts: () => _list.Folders.Take(150).Select(f => Below(f.Path)))
                .Fill(NewColumn, FolderColumn, NameColumn);
            _sort = new HeaderSort(List, SortBy)
                .Column(NameColumn, "name", descendingFirst: false)
                .Column(StateColumn, "state", descendingFirst: false)
                .Column(NewColumn, "new", descendingFirst: false)
                .Column(KindColumn, "kind", descendingFirst: false)
                .Column(ChangedColumn, "changed", descendingFirst: false)
                .Column(FolderColumn, "folder", descendingFirst: false);
            _columns.Choose(_sort, NewColumn, usual: c => c == StateColumn || _roomy && (c == ChangedColumn || c == FolderColumn && _folders));
            _columns.AsAdded = SortAsAdded;
            _progressTimer.Tick += (s, e) => ShowProgress();
            List.ContextMenuOpening += List_ContextMenuOpening;
            EmptyWords.Text += " " + ToolList.FilledByHand;
            EmptyPreview.ContextMenu = new ContextMenu();   // without one, the event does not come
            EmptyPreview.ContextMenuOpening += List_ContextMenuOpening;
            ToolList.RemoveOnDel(List, () => RemovePicked());
            NameFilter.FilterChanged += (s, e) => FilterFiles();
            NameFilter.LeadsTo(List, () => _filtering, choose: false);
            List.PicksChanged += ShowStrip;
            List.SelectionChanged += Example_SelectionChanged;
            List.SizeChanged += (s, e) => { if (e.WidthChanged) FitColumns(); };
            RulesPane.SizeChanged += (s, e) => ShowFigures();
            Panes.SideChanged += ShowState;
            Figures.Children.Add(_newNames);
            Figures.Children.Add(_sameNames);
            Figures.Children.Add(_attention);
            foreach (var (figure, only) in Listed) figure.LeadTo(null, () => ShowOnly(_only == only ? Only.All : only));
            _ruleOrder = new OrderDrag(RuleList, Orientation.Vertical, (from, gap) => MoveRule(from, gap > from ? gap - 1 : gap));
            OfferRules();
            OfferClash();
            BuildRules();
            ShowRows(sameFiles: false);
            Replan();
        }

        // Where the list is too narrow for them the dates and folders make room for the names, and folders that the headings in
        // the list already say are not said again - unless these columns were chosen.
        bool _roomy = true, _folders = true;

        void FitColumns()
        {
            bool roomy = List.ActualWidth <= 0 || List.ActualWidth >= 700, folders = _heads == null || !HeadsSayFolders();
            if (_roomy == roomy && _folders == folders) return;
            (_roomy, _folders) = (roomy, folders);
            _columns.ApplyChoice();
        }

        /// <summary>
        /// An undo, made here or anywhere else (Settings): the rows follow the items it gave their names back - the old
        /// names again, the rules still in place, ready to rename again - and a run it undid is no longer offered to
        /// be undone here. (This page's own Undo reads the disk again after it, for what else changed.)
        /// </summary>
        internal void FollowUndo(string log, IReadOnlyDictionary<string, string> items)
        {
            // (a part of it can go back alone, with an earlier run: the rest can still be undone here)
            if (!_running && !System.IO.File.Exists(log) && _logs.RemoveAll(own => string.Equals(own, log, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                if (_logs.Count == 0) { _done = null; _previewAgain = false; }
                _undoCount = Math.Max(0, _undoCount - items.Count);
                ShowState();
            }
            if (_list.Count == 0) return;
            if ((_changing > 0 || _check != null) && !_running)
            {
                // a change of the list is under way: this one follows it, on the list it makes
                Change((list, ct) => list.Restored(items), sameFiles: true);
                return;
            }
            var restored = _list.Restored(items);
            if (ReferenceEquals(restored, _list)) return;
            if (_running) { _list = restored; return; }   // (this page's own undo: it reads the list again when it is done)
            SetList(restored, sameFiles: true);
            ShowState();
        }

        public bool HoldsWork => _list.Count > 0;

        public void Detach()
        {
            _exampleVersion++;
            _planAgain = false;
            _build?.Stop.Cancel();
            StopCheck();
            _filterEdit?.Cancel();
            _planStop?.Cancel();
            _columns.Detach();
            _progressTimer.Stop();
        }

        IEnumerable<string> Sample(Func<int, string> text) => Enumerable.Range(0, Math.Min(150, _list.Count)).Select(text);

        /// <summary>Why a path is never renamed (a protected place); asked once per folder when it is read.</summary>
        internal static (Func<string, string> Files, Func<string, string> Folders) Protect()
        {
            var apps = AppState.I.Apps.All.Select(a => (a.DiskFolder, a.Name));
            return (Safety.CannotRenameFile, Safety.RenameFolderCheck(apps));
        }

        internal static string FolderRestriction(FileTree tree, int node, string path, Func<string, string> protect) =>
            FolderRestriction(path, protect, tree.Has(node, NodeFlags.Junction | NodeFlags.Reparse), tree.Has(node, NodeFlags.Offline), tree.Has(node, NodeFlags.System));

        internal static string FolderRestriction(string path, Func<string, string> protect, bool link, bool cloud, bool system) =>
            protect(path) is string reason ? SafetyReasons.Say(reason, Words.Get)
                : link ? Words.Get("SpaceTide keeps linked folders at their original names.")
                : cloud ? Words.Get("The folder is only available in the cloud.")
                : system ? Words.Get("Windows marks this as a system folder.") : null;

        // ------------------------------------------------------------------ the page comes and goes

        /// <summary>Shown again: the folders are looked at again, as files may have come, gone or changed meanwhile.</summary>
        public void Activated()
        {
            if (_format != Settings.Current.Written)
            {
                _format = Settings.Current.Written;
                _shownVersion++;
                _rows?.Each(row => row.Refresh());
                _columns.ContentChanged();
            }
            // (a drive's worth of folders that Windows keeps no record for is read again only when that is asked for)
            CheckList(again: _list.Folders.Length <= 5000);
        }

        /// <summary>The page is left: if files of the scan were renamed here, the scan is brought up to date now -
        /// once, however many runs there were - so the other pages show the new names.</summary>
        public void Left()
        {
            StopCheck();   // (it goes on when the page is shown again)
            RefreshNames();
        }

        void RefreshNames()
        {
            if (!_scanStale || _running) return;
            _scanStale = false;
            var folders = _staleFolders;
            _staleFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _main.RefreshAfterFileChanges(folders);
        }

        /// <summary>Keys the window passes on while this page is shown; true when the key was for it.</summary>
        public bool OnKey(Key key, ModifierKeys mods, bool typing)
        {
            if (mods != ModifierKeys.Control) return false;
            if (key == Key.Enter)
            {
                Rename_Click(null, null);
                return true;
            }
            return key == Key.V && Paste(typing);
        }

        bool Paste(bool typing)
        {
            var paths = V.ClipboardPaths(typing);
            if (paths == null || paths.Length == 0) return false;
            TakeDropped(paths);
            return true;
        }

        internal void DefaultAction(bool typing)
        {
            // The window handles Enter before the focused text box sees it.
            if (typing && _suggestions?.Handle(Key.Enter) == true) return;
            if (_running || _changing > 0 || _planning) return;
            if (PreviewBtn.IsVisible || RenameBtn.IsVisible && RenameBtn.IsEnabled) Rename_Click(null, null);
            else if (!typing && _list.Count == 0) Add_Click(null, null);
        }

        // ------------------------------------------------------------------ the preview

        /// <summary>A rule changed (RenameView.Rules.cs), or how taken names are settled.</summary>
        void RulesChanged()
        {
            if (_running) { if (_quiet) _editedWhileChecking = true; return; }
            (RuleList.SelectedItem as RuleItem)?.RefreshDescription();
            // sorted by what the rules made of the names: with the rules changed, the list is no longer in that order
            if (_sort.Key == "new" || _sort.Key == "state") _sort.Set(null, false);
            _previewAgain = false;
            _done = null;
            _addingStopped = false;
            // a variable being written is no mistake yet: the names stay as they are until its list closes
            if (_unfinished = _suggestions?.Writing == true && _open?.Template.CompileError != null) ShowStrip();
            else Replan();
        }

        bool _unfinished;

        /// <summary>
        /// Works out what the rules do to the list, and shows it.  A few thousand files are done here and now - less
        /// than a trip to another thread would take; more are done on other threads, and what changed meanwhile
        /// is worked out right after (once, however many keys were pressed).
        /// </summary>
        async void Replan(bool readAll = false)
        {
            // (while a run's result is shown, its rows say what the run did: a preview made now - by a
            // detail read late - would put the rules on the new names under the run's own lines. What leaves the
            // result - other rules, a filter, other items, Back, Undo - says so first.)
            if (_running || _filtering || _done != null || _planHeld) return;
            _exampleVersion++;
            if (_planning)
            {
                _planAgain = true;
                _planStop?.Cancel();
                return;
            }
            bool Samples() => MatchCount > 0 && (RuleSet.WantsTags(Rules) || RuleSet.WantsDates(Rules) && _list.AnyUnfilled());
            bool sample = Samples();
            string activity = readAll && _shown?.Rules.Sources == (FileTags.Sources.Photo | FileTags.Sources.Video)
                ? Words.Get("Looking for dates inside photos and videos") : readAll ? Words.Get("Reading tags for the name preview") :
                sample ? Words.Get("Sampling files for the rename preview") : Words.Get("Checking proposed names");
            using var loading = Loading.Begin(this, activity, delayBar: true);
            _planning = true;
            _planFailed = null;
            try
            {
                do
                {
                    bool superseded = _planAgain;
                    bool tags = superseded ? Samples() : sample;
                    _planAgain = false;
                    var list = _list;
                    var included = _included;
                    var rules = Rules.Select(r => r.Copy()).ToList();
                    var clash = _clash;
                    bool quick = !tags && list.Count <= 4000 && (long)rules.Count * list.Count <= 32000;
                    if (!quick && !readAll) SayUpdating();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    RenamePlan plan;
                    if (quick) plan = RenamePlan.Make(list, rules, clash, included: included, say: Words.Get);
                    else if (!tags)
                    {
                        // A new keystroke, filter or list replaces this entire plan. Stop before
                        // building millions of obsolete names and resolving their conflicts.
                        using var cts = _planStop = new CancellationTokenSource();
                        try
                        {
                            // Let a burst of typing settle before allocating another drive-sized plan.
                            if (superseded && MatchCount >= 100000) await Task.Delay(40, cts.Token);
                            await Dispatcher.Yield(DispatcherPriority.Loaded);   // (it takes every processor: once the list is drawn)
                            plan = await Task.Run(() => RenamePlan.Make(list, rules, clash, cts.Token, included, null, Words.Get, previewOnly: true), cts.Token);
                        }
                        catch (OperationCanceledException) when (cts.IsCancellationRequested) { continue; }
                        finally { _planStop = null; }
                        if (cts.IsCancellationRequested) continue;
                    }
                    else
                    {
                        using var cts = _planStop = new CancellationTokenSource();
                        _readingAll = readAll;
                        readAll = false;   // a superseding edit starts a fresh sample
                        if (_readingAll)
                        {
                            _reading = Words.Get("Preparing the full preview…");
                            _readShare = -1;
                            ShowState();
                        }
                        int selected = (List.SelectedItem as Row)?.Index ?? -1;
                        int first = _view?.FirstOrDefault() ?? 0;
                        bool exampleShown = false;
                        var progress = new RenamePlan.TagPreview
                        {
                            First = selected >= 0 ? selected : first,
                            PageStart = first, SampleSize = _readingAll ? 0 : 8,
                            PhotoCacheMinimum = _readingAll ? 2048 : (int?)null,
                            Show = _readingAll ? null : (i, example) => Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (_planStop != cts || cts.IsCancellationRequested || _list != list || _running ||
                                    (List.SelectedItem is Row row && row.Index != i)) return;
                                exampleShown = true;
                                DisplayExample(list.Name[i], list.Tags[i], example, null, -1, false);
                            }))
                        };
                        // Cached edits usually finish before the first tick. Avoid clearing and
                        // rebuilding all visible rows twice for every keystroke.
                        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                        bool reading = false;
                        timer.Tick += (s, e) =>
                        {
                            int total = progress.Total;
                            if (total == 0 || cts.IsCancellationRequested || _running) return;
                            if (!reading && !_readingAll)
                            {
                                _shown = null;
                                _shownVersion++;
                                _rows?.Each(row => row.Refresh());
                                if (!exampleShown) ResetExample();
                            }
                            reading = true;
                            int read = Volatile.Read(ref progress.Read);
                            string eta = loading.Report((double)read / total);
                            bool photos = (progress.Sources & ~(FileTags.Sources.Photo | FileTags.Sources.Video)) == 0;
                            string what = !_readingAll ? Words.Get("Sampling, {0} of {1}") : progress.Folders ? Words.Get("Reading folders for dates, {0} of {1}") : photos ? Words.Get("Reading photo and video details, {0} of {1}") : Words.Get("Reading file tags, {0} of {1}");
                            _reading = read < total ? string.Format(what, read.ToString("N0"), progress.Folders ? total.ToString("N0") : ToolList.Items(total, 0, of: true)) + (eta.Length > 0 ? ", " + eta : "")
                                : _readingAll ? Words.Get("Checking names for conflicts…") : Words.Get("Preparing examples…");
                            int skipped = MatchCount - total;
                            _readTip = !_readingAll ? Words.Get("Automatically checking examples") : skipped <= 0 ? Words.Get("Full preview in progress") :
                                skipped == 1 ? Words.Get("1 item already checked or skipped") : string.Format(Words.Get("{0} items already checked or skipped"), skipped.ToString("N0"));
                            if (progress.Folders) _readTip = Words.Get("The scan has no creation dates, so SpaceTide reads them from the folders.");
                            else _readTip += "\n" + ExplainReads(progress.Rules);
                            _readShare = (double)read / total;
                            ShowStrip();
                        };
                        timer.Start();
                        try
                        {
                            plan = await Task.Run(() => RenamePlan.Make(list, rules, clash, cts.Token, included, progress, Words.Get));
                        }
                        catch (OperationCanceledException) when (cts.IsCancellationRequested) { continue; }
                        finally
                        {
                            timer.Stop();
                            if (reading) loading.Report(-1);
                            _planStop = null;
                            _readingAll = false;
                            _reading = _readTip = null;
                        }
                        if (cts.IsCancellationRequested) continue;
                    }
                    if (_running || _planAgain || _planHeld || !ReferenceEquals(list, _list) || plan.Edits != list.Edits || included != _included || _filtering) continue;
                    _shown = plan;
                    _shownVersion++;
                    ShowRows();
                    _planned = TimeSpan.FromMilliseconds(Math.Ceiling(clock.Elapsed.TotalMilliseconds));
                    if (plan.Pending > 0 && List.SelectedItem is Row { IsName: true } chosen && plan.State[chosen.Index] == FileState.Pending)
                    {
                        _planAgain = true; // selection moved while the sample was being read
                        continue;
                    }
                    ShowExample();
                } while (_planAgain && !_filtering && !_running && !_planHeld);
            }
            catch (Exception ex)
            {
                App.WriteCrash("rename plan", ex);
                _shown = null;
                _planFailed = string.Format(Words.Get("Could not preview the new names: {0}"), CopyStatus.Reason(ex.Message));
            }
            finally
            {
                _planning = false;
                if (_tidyAfterPreview && !_filtering)
                {
                    _tidyAfterPreview = false;
                    if (_list.Count == 0) _main.TidyUpLater();
                }
            }
            ShowState();
        }

        void SayUpdating()
        {
            RenameBtn.IsEnabled = false;
            ExampleLabel.Text = "";
            ExampleName.Text = Rules.Count == 0 ? "" : Words.Get("Updating preview…");
            ShowRuleProblem(-1, null, false);
        }

        static string Items(int count, int directories) => ToolList.Items(count, directories);

        int MatchCount => _included?.Length ?? _list.Count;
    }
}
