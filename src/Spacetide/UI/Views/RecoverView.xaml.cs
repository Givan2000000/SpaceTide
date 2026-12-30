using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// Recover: deleted files that can still be had back.  Two kinds, kept apart because what can be promised
    /// differs: items in the Recycle Bin are put back exactly as they were; files deleted for good are looked for in
    /// the drive's own records (administrator rights), and each is read from the drive in full and judged by what it
    /// holds before the page calls it complete.  A file that is no longer whole but still there in part is said to
    /// be just that, with how much of it is left; what is left is saved only when asked for, and into a folder of
    /// its own - never among the complete files.  Where Windows keeps restore points of the drive, a file that the
    /// drive itself no longer holds whole is looked for in them, and so are the deleted files of which only Windows'
    /// record of changes still knows the name.  Restoring writes to a folder on another drive, never to the drive
    /// a file was deleted from - there every byte written could land on a file being looked for.  The page deletes
    /// nothing and changes nothing on the drive it looks at.
    /// </summary>
    public partial class RecoverView : UserControl, IActivatable, IDetachable, IPageBar, IPageMenu, IRefreshable, IHoldsWork
    {
        int _format = Format.SizeFormatKey;
        readonly MainWindow _main;
        readonly GridColumns _columns;
        readonly HeaderSort _sort;
        readonly TypingPace _searchDelay;
        NameSearch.Query _pendingFilter;
        string _problem;                        // why nothing can be listed: the name filter or the dates
        RecoverySource[] _sources = Array.Empty<RecoverySource>();
        string _target;
        int _binVersion;
        bool _detached;
        Task _work = Task.CompletedTask;
        readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        bool HasSearch => _sources.Any(source => source.Search != null);
        /// <summary>From a search until the page lets go of it, SpaceTide saves nothing of its own on the drives searched.</summary>
        IDisposable _writeHold;
        /// <summary>The drives of the last search (null before one).</summary>
        List<string> _heldRoots;
        CancellationTokenSource _checking;
        Task _checkTask = Task.CompletedTask;
        bool _ready;
        readonly HashSet<string> _binMarks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Figure _whole = new Figure(Words.Get("Complete")), _part = new Figure(Words.Get("Partial")), _open = new Figure(Words.Get("Not checked yet"));
#if TESTS
        bool _demo;
        bool _madeUp;       // screenshots and the trial on a made-up drive: no real drive is looked at
#else
        const bool _demo = false, _madeUp = false;
#endif
        static bool MayReadDrives => Elevation.IsAdministrator;
        bool MayRead => _madeUp || MayReadDrives;

        PlacePick _place;
        PageBar _bar;
        public PageBar Bar => _bar ??= new PageBar { Start = _place, Top = Top };

        public RecoverView(MainWindow main)
        {
            _main = main;
            _searchDelay = new TypingPace(250, () =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                Rebuild();
                _searchDelay.Took(clock.ElapsedMilliseconds);
            });
            InitializeComponent();
            Work.UseWords();
            FileChecks.UseWords();
            Search.Answers = NameSearch.RowFacts.File;
            Search.Tag = SearchBox.OfFileTypes;
            Search.LeadsTo(List, () => _searchDelay.IsEnabled || _collecting);
            if (Elevation.IsAdministrator) Shield.Visibility = Visibility.Collapsed;
            _place = new PlacePick(Locations);
            foreach (var figure in new[] { _whole, _part, _open }) Figures.Children.Add(figure);
            _whole.LeadTo(null, () => ShowOnly(StateWhole));
            _part.LeadTo(null, () => ShowOnly(StatePart));
            _open.LeadTo(null, () => ShowOnly(StateOpen));
            PrevRange.Content = Words.Get("Previous");
            NextRange.Content = Words.Get("Next");
            PathCopy.Keys(List, PickedPaths);
            IEnumerable<string> Texts(Func<RecoverRow, string> text) => Enumerable.Range(0, Math.Min(_shown.Count, 400)).Select(i => text(_shown[i]));
            _columns = new GridColumns(List, "recover")
                .Marks(MarkColumn)
                .Add(NameColumn, "name", min: 150, max: 300, texts: () => Texts(r => r.Name), pad: 22 + 26)
                .Add(SizeColumn, "size", min: 70, max: 120, texts: () => Texts(r => r.SizeText), semiBold: true)
                .Add(StateColumn, "state", min: 128, max: 220, texts: () => Texts(r => r.StateText), semiBold: true, pad: 12 + 20)
                .Add(WhenColumn, "when", min: 100, max: 190, texts: () => Texts(r => r.WhenText))
                .Add(TypeColumn, "type", min: 64, max: 150, texts: () => Texts(r => r.TypeText))
                .Add(FolderColumn, "folder", min: 100, max: 260, texts: () => Texts(r => r.FolderText)).Fill(FolderColumn, NameColumn).Whole(NameColumn, 220).GiveWay(TypeColumn, FolderColumn, WhenColumn);
            ButtonMenu.Under(ColumnsButton, _columns.Menu);
            _sort = new HeaderSort(List, (key, descending) => Rebuild(live: true))
                .Column(NameColumn, "name", descendingFirst: false)
                .Column(SizeColumn, "size", descendingFirst: true)
                .Column(StateColumn, "state", descendingFirst: false)
                .Column(WhenColumn, "when", descendingFirst: true)
                .Column(TypeColumn, "type", descendingFirst: false)
                .Column(FolderColumn, "folder", descendingFirst: false);
            _sort.Set("when", true);
            _columns.Choose(_sort, NameColumn, column => true);
            Frame.Attach(List);
            Notice.Closing += ShowNotice;
            _checkRefresh.Tick += (s, e) => RefreshChecks();
            IsVisibleChanged += (s, e) => UpdateWriteHold();
            KindFilter.Fill(Kinds, Kind_Changed);
            LoadParts();
            MainWindow.OnResetLayouts(this, () => { _scanHeight = 0; _scanFolded = null; PlaceScan(); });
            _ready = true;
            Rebuild();
            Task.Run(() => DropCopies(LeftBehind()));
        }

        /// <summary>
        /// The drives of the last search stay held (AppData.HoldWrites) while this page is on screen and while its search
        /// runs: leaving Recover lets SpaceTide save its own data there again, and coming back holds them again.
        /// </summary>
        void UpdateWriteHold()
        {
            bool wanted = !_detached && _heldRoots != null && (IsVisible || !_work.IsCompleted);
            if (wanted && _writeHold == null)
            {
                _writeHold = AppData.HoldWrites(_heldRoots);
                Settings.Current.WaitForSave();
            }
            else if (!wanted && _writeHold != null)
            {
                var held = _writeHold;
                _writeHold = null;
                held.Dispose();
            }
        }

        public bool HoldsWork => !_demo && HasSearch;

        public void Detach()
        {
            _detached = true;
            CloseDetails();
            _listVersion++;
            _main.ShowToolActivity(this, "recover", null);
            _lifetime.Cancel();
            _writeHold?.Dispose();
            _writeHold = null;
            _automaticChecks = false;
            _checking?.Cancel();
            _checkRefresh.Stop();
            _searchDelay.Stop();
            _columns.Detach();
            var sources = _sources;
            Task.WhenAll(_checkTask, _work, _listReaders, _previewRead).ContinueWith(_ =>
            {
                if (_home != null) DropCopies(new[] { _home });
                foreach (var source in sources) source.ClearSearch();
            });
        }

        public void Activated()
        {
            _columns.ApplyChoice();
            if (_detached) return;
            if (_format != Format.SizeFormatKey)
            {
                DateNavigator.Rewrite(DateFrom);
                DateNavigator.Rewrite(DateThrough);
                _format = Format.SizeFormatKey;
                Rebuild(live: true);
                _columns.ContentChanged();
            }
#if TESTS
            if (_madeUp) return;
#endif
            if (InitialLocations != null) LoadInitialLocations();
            else if (!_switching && !_choosing && BinSources.Length > 0) _ = LoadBins(BinSources);
        }

        // Refresh and F5 read the Recycle Bin again; the drives are only searched when that is asked for
        public bool CanRefresh => !_madeUp && !_switching && !_choosing && _work.IsCompleted && BinSources.Length > 0;
        public string RefreshTip => Words.Get("Read the Recycle Bin again") + " (F5)";
        public void Refresh() => _ = LoadBins(BinSources);

        // ------------------------------------------------------------------ the menus

        public void FillMenu(PageMenu menu)
        {
            Panes.Offer(menu);
            if (ShowDeleted.IsChecked == true && _runs != null)
                menu.Add(ScanTitle.Text, () => ScanDetails_Click(null, null), on: !ScanFolded);
            menu.Line();
            menu.Add(Words.Get("Read the Recycle Bin again"), Refresh, "IcRefresh", keys: "F5", enabled: CanRefresh);
            menu.Add(Words.Get("Action log"), () => _main.ShowView("log"), "IcHistory", tip: Words.Get("File changes made by SpaceTide on this PC"));
        }

        void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (!ToolList.PickRowAt(List, e)) { e.Handled = true; return; }
            var rows = PickedRows();
            var menu = List.ContextMenu;
            menu.Items.Clear();
            var page = new PageMenu(menu.Items);
            bool can = RestoreRefused() == null;
            var row = rows[0];
            bool opens = rows.Count == 1 && CanOpen(row);
            if (opens) page.Add(Words.Get("Open"), () => OpenFile(row), "IcFile", keys: Words.Get("Enter"));
            if (rows.Count == 1 && _preview != null) page.Add(Words.Get("Preview"), ShowLarge, "IcExpand", keys: opens ? null : Words.Get("Enter"));
            if (rows.Count == 1 && row.State == RecoverState.Partly) page.Add(Words.Get("Save partial file…"), () => Restore(rows), "IcDownload", enabled: can);
            else page.Add(rows.Count == 1 ? Words.Get("Restore…") : string.Format(Words.Get("Restore {0} selected…"), rows.Count.ToString("N0")), () => Restore(rows), "IcUndo",
                enabled: can && rows.Any(r => RecoverStates.CanMark(r.State)));
            bool marked = rows.All(r => r.Marked || !r.CanMark);
            page.Add(Words.Get(marked ? "Remove mark" : "Mark for restoring"), () => MarkRows(rows, !marked), "IcCheck", keys: Words.Get("Space"), enabled: rows.Any(r => r.CanMark));
            if (rows.Any(r => r.State == RecoverState.NotChecked))
                page.Add(Words.Get("Check now"), () => StartCheck(rows.Where(r => r.State == RecoverState.NotChecked).ToList()), "IcSearch", enabled: CanStartCheck && !_demo);
            if (!PickedPaths().Any(path => !string.IsNullOrEmpty(path))) return;
            page.Line();
            PathCopy.Add(menu, List, PickedPaths, rows.Count == 1 ? null : Words.Get("Copy paths"));
        }

        IEnumerable<string> PickedPaths() => PickedRows().Select(row => row.OriginalPath());

        // ------------------------------------------------------------------ what is known about the drives

        /// <summary>What this drive does with deleted files - said before anyone counts on getting one back.</summary>
        void ShowNotice()
        {
            bool deleted = ShowDeleted.IsChecked == true;
            // A result filter never changes which drives might still hold wanted files.
            if (!deleted || _runs == null && !HasSearch)
            {
                Notice.Show(null);
                _place.Warn(null, null);
                return;
            }
            var sources = _sources;
            string Roots(IEnumerable<RecoverySource> of) => string.Join(", ", of.Select(source => source.Volume.Root).Distinct(StringComparer.OrdinalIgnoreCase));
            var erasing = sources.Where(source => source.ErasesDeleted == true).ToArray();
            string first = string.Format(Words.Get("Avoid saving to {0} until you’ve recovered the files you want."), Roots(sources));
            string text = null;
            if (sources.Length > 1)
            {
                text = erasing.Length > 0 ? string.Format(Words.Get("Deleted data may already be erased on {0}."), Roots(erasing)) : Words.Get("Deleted files may still be recoverable until their space is reused.");
            }
            else if (sources.Length == 1)
            {
                text = Words.Get(erasing.Length > 0 ? "This drive can erase deleted files within seconds." : sources[0].ErasesDeleted == false ? "Deleted files may still be recoverable until their space is reused."
                    : "SpaceTide checks each file it finds to see what is left of it.");
            }
            if (sources.Any(source => source.Search?.UnreadableIndexBlocks > 0)) text += " " + Words.Get("Parts of the drive's file index could not be read. Some names may be missing.");
            long unreadable = sources.Sum(source => source.Free?.UnreadableClusters ?? 0);
            if (unreadable > 0) text += " " + string.Format(Words.Get("Parts of the free space that could not be read: {0}."), unreadable.ToString("N0"));
            if (sources.Any(source => AppData.IsOnDrive(source.Volume.Root)))
                text += " " + Words.Get("SpaceTide keeps its own data on this drive, so from a search until you leave Recover it saves nothing there.");
            Notice.Show(text, first: first);
            _place.Warn(first, Notice.Silenced ? Notice.ShowAgain : null);
        }

        /// <summary>After a search: whether Windows keeps restore points of the drive - the one way back from a drive that erases.</summary>
        static string PointsNote(RecoverySource source)
        {
            var points = source.Search?.Points.Points;
            if (points == null || !source.Volume.IsNtfs) return null;
            if (points.Count == 0) return Words.Get("No restore points were found for this drive.");
            return points.Count == 1
                ? string.Format(Words.Get("Found 1 restore point for this drive. The newest is from {0}. SpaceTide checks them for earlier copies."), RecoverRow.Moment(points[0].Made))
                : string.Format(Words.Get("Found {0} restore points for this drive. The newest is from {1}. SpaceTide checks them for earlier copies."), points.Count.ToString("N0"), RecoverRow.Moment(points[0].Made));
        }


        // ------------------------------------------------------------------ what a check says

        /// <summary>The day of the restore point a file is taken from, for the list.</summary>
        static string AsOf(Recovery.Outcome o) =>
            o.Proof == Proof.RestorePoint ? Format.MonthDay(Format.FromFileTime(o.Copy.From.Made)) : null;

        static string WrittenTip(Recovery.Outcome o) => string.Format(Words.Get("Written to {0} and read back."), o.Path) + " " + TipOf(o);

        static string TipOf(Recovery.Outcome o)
        {
            if (o.Proof == Proof.Partly) return Recovery.InPart(o, Words.Get);
            if (o.Proof == Proof.RestorePoint)
                return o.What + "." + " " + (o.OnDrive.Length > 0 ? string.Format(Words.Get("(On the drive itself: {0}.)"), o.OnDrive)
                                                                   : Words.Get("(The drive reused this file's record. Only Windows' record of changes still has its name.)"));
            if (o.Proof == Proof.NotRead && o.What.StartsWith("only its name", StringComparison.Ordinal)) return char.ToUpper(o.What[0]) + o.What.Substring(1) + ".";
            if (o.Proof == Proof.InRecord && o.What == Recovery.EmptyFile) return Words.Get("The file was empty. Restoring it brings back only its name.");
            string how = o.Proof == Proof.EveryByte ? Words.Get("The entire file was read, and its own check data shows no damage.")
                       : o.Proof == Proof.InRecord ? Words.Get("The complete file fits inside its file record.")
                       : o.Proof == Proof.Structure ? Words.Get("Read in full, and it looks fine. Small damage can go unnoticed.")
                       : o.Proof == Proof.NoCheck ? Words.Get("Data remains, but the check could not confirm it belongs to this file.")
                       : "";
            string older = o.Copy == null ? "" : " " + string.Format(Words.Get("A previous version from {0} is in a restore point."), Format.Day(Format.FromFileTime(o.Copy.From.Made)));
            return (how + " " + (o.What.Length > 0 ? char.ToUpper(o.What[0]) + o.What.Substring(1) + "." : "")).Trim() + older;
        }

        /// <summary>The row says what was found of its file.</summary>
        static void Said(RecoverRow row, Recovery.Outcome o)
        {
            // (of a file whose record is gone, the size is known only once a restore point has it)
            if (row.Deletion >= 0 && o.Proof == Proof.RestorePoint) row.Size(o.Bytes);
            row.Set(RecoverStates.Of(o, row.File < 0), TipOf(o), o.Share, AsOf(o));
        }

        // ------------------------------------------------------------------ what is chosen, and what is marked

        void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingRows) return;
            UpdateBar();
        }

        void CloseDetails_Click(object sender, RoutedEventArgs e) => List.UnselectAll();

        List<RecoverRow> PickedRows() => List.SelectedItems.Cast<RecoverRow>().OrderBy(row => row.Place).ToList();

        void List_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.None && ListSelection.DoubleClicked(List, e) is RecoverRow row)
                OpenFile(row);
        }

        void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && _detailed != null)
            {
                e.Handled = true;
                if (!e.Held()) OpenFile(_detailed);
                return;
            }
            bool all = e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control;
            if (!all && (e.Key != Key.Space || Keyboard.Modifiers != ModifierKeys.None || List.SelectedItems.Count == 0)) return;
            e.Handled = true;
            if (all)
            {
                MarkEverything(MarkAll.IsChecked != true);
                return;
            }
            var rows = PickedRows();
            MarkRows(rows, rows.Any(row => row.CanMark && !row.Marked));
        }

        bool _marking;

        void MarkRows(List<RecoverRow> rows, bool on)
        {
            _marking = true;
            foreach (var row in rows) row.Marked = on;
            _marking = false;
            UpdateBar();
        }

        static string BinKey(RecoverRow row) => row.BinItem.Note ?? row.BinItem.Original;

        void MarkChanged(RecoverRow row, bool on)
        {
            if (!row.OfDrive && on) _binMarks.Add(BinKey(row));
            else if (!row.OfDrive) _binMarks.Remove(BinKey(row));
            if (_marking) return;
            // what is marked is also shown: how much of it is there, and what that looks like
            if (on && _space == null && !List.SelectedItems.Contains(row)) List.SelectedItem = row;
            UpdateBar();
        }

        void MarkAll_Click(object sender, RoutedEventArgs e) => MarkEverything(MarkAll.IsChecked == true);

        void MarkEverything(bool on)
        {
            if (on) MarkListed(RecoverStates.CanMark);
            else ClearMarks();
        }

        /// <summary>Marks what is listed and in one of these states; what was marked before stays so.</summary>
        void MarkListed(Func<RecoverState, bool> which)
        {
            _marking = true;
            foreach (long entry in _listing.Entries)
            {
                int source = (int)(entry >> 32), key = (int)entry;
                if (source == Loose) { if (which(_listing.Loose[key].State)) _listing.Loose[key].Marked = true; }
                else if (which(_listing.Sources[source].StateOf(key))) _listing.Sources[source].SetMark(key, true);
            }
            _marking = false;
            ShowMarks();
        }

        void MarkComplete_Click(object sender, RoutedEventArgs e) => MarkListed(RecoverStates.Complete);

        void ClearMarks_Click(object sender, RoutedEventArgs e) => ClearMarks();

        void ClearMarks()
        {
            if (ShowBin.IsChecked == true)
            {
                _binMarks.Clear();
                foreach (var row in _listing.Loose) row.Remark(false);
            }
            else foreach (var source in _sources) source.ClearMarks();
            ShowMarks();
        }

        void ShowMarks()
        {
            _shown.Each(row => row.MarkChanged());
            UpdateBar();
        }

        /// <summary>All that is marked, also what a filter hides.</summary>
        (int Files, long Bytes, int Partial) AllMarked()
        {
            if (ShowBin.IsChecked != true) return (_sources.Sum(s => s.Marked), _sources.Sum(s => s.MarkedBytes), _sources.Sum(s => s.MarkedPartial));
            var items = MarkedItems().ToList();
            return (items.Count, items.Sum(item => item.Item.Size), 0);
        }

        IEnumerable<(RecoverySource Source, RecycleBinList.Item Item)> MarkedItems() =>
            _binMarks.Count == 0 ? Enumerable.Empty<(RecoverySource, RecycleBinList.Item)>()
                : BinSources.SelectMany(source => source.Bin.Items.Where(item => item.Present && source.Includes(item.Original) && _binMarks.Contains(item.Note ?? item.Original)).Select(item => (source, item)));

        // ------------------------------------------------------------------ what the page says of all of it

        void ShowOnly(RadioButton state)
        {
            if (ShowBin.IsChecked != true) state.IsChecked = true;
        }

        void UpdateBar()
        {
            bool bin = ShowBin.IsChecked == true, checking = !_checkTask.IsCompleted;
            int checkedFiles = _sources.Sum(source => source.CheckedCount), total = _sources.Sum(source => source.Candidates.Count + source.Gone.Count);
            if (_scanStop != null) UpdateRecoveryActivity();
            else if (!_detached)
                _main.ShowToolActivity(this, "recover", checking ? string.Format(Words.Get("Checking deleted files ({0} of {1} checked)"), checkedFiles.ToString("N0"), total.ToString("N0")) : null,
                    StopChecks, _checking?.IsCancellationRequested == true,
                    recoveryDrives: checking ? _sources.Count(s => !s.CheckTask.IsCompleted) : 0, stopLabel: Words.Get("Stop file checks"),
                    fraction: total == 0 ? -1 : checkedFiles / (double)total, pause: checking ? _checkPause : null);
            bool stopped = !_automaticChecks && _runs != null && (checkedFiles < total || _scanStop?.IsCancellationRequested == false);
            ShowCheckProgress(checking, stopped, checkedFiles, total);
            UpdateFreeSpaceButton();
            var files = new int[RecoverStates.Count];
            var bytes = new long[RecoverStates.Count];
            if (!bin) foreach (var source in VisibleSources) source.AddCounts(files, bytes);
            ShowSummary(bin, files, bytes);
            ShowFigures(bin, files);
            ShowStrip(bin, files);
            ShowSide();
        }

        static int Sum(int[] files, Func<RecoverState, bool> which)
        {
            int sum = 0;
            for (int s = 0; s < files.Length; s++) if (which((RecoverState)s)) sum += files[s];
            return sum;
        }

        void ShowSummary(bool bin, int[] files, long[] bytes)
        {
            int count = _shown.Count;
            bool still = !bin && _runs?.Any(run => !run.Done) == true;
            Summary.Text = still ? string.Format(Words.Get("{0} files so far"), count.ToString("N0"))
                : bin ? ToolList.Count(count, "item", "items") + (count > 0 ? ", " + Format.Bytes(_listing.Loose.Sum(row => row.Bytes)) : "") : ToolList.Count(count, "file", "files");
            Summary.Visibility = still || count > 0 || (bin ? BinRead : Searched) ? Visibility.Visible : Visibility.Collapsed;
            Time.Show(bin ? _binTook : still ? null : _searchTook);
            int all = bin ? VisibleSources.Sum(source => source.Bin.Items.Count(item => item.Present && source.Includes(item.Original))) : files.Sum();
            ActiveFilters.Say(count, all, Search.PatternNotice, bin ? "{0} of {1} items shown" : "{0} of {1} files shown");
            Summary.ToolTip = bin || files.Sum() == 0 ? null : Counted(files, bytes);
        }

        /// <summary>All that is known of what was found, in numbers.</summary>
        string Counted(int[] files, long[] bytes)
        {
            string N(int number) => number.ToString("N0");
            var sources = VisibleSources.ToArray();
            int couldBeWhole = sources.Sum(s => s.CouldBeWhole), lostPart = sources.Sum(s => s.LostPart), carved = sources.Sum(s => s.Free?.Count ?? 0);
            int others = sources.Sum(s => s.Candidates.Count + s.Gone.Count) - couldBeWhole - lostPart;
            int restored = files[(int)RecoverState.Restored], saved = files[(int)RecoverState.SavedInPart];
            int fromPoints = files[(int)RecoverState.InPoint] + files[(int)RecoverState.AsOfPoint];
            long wholeBytes = 0;
            for (int s = 0; s < bytes.Length; s++) if (RecoverStates.Complete((RecoverState)s)) wholeBytes += bytes[s];
            string whole = N(Sum(files, RecoverStates.Complete)), partly = N(files[(int)RecoverState.Partly]), maybe = N(files[(int)RecoverState.CannotCheck]), gone = N(Sum(files, RecoverStates.Gone));
            return string.Format(Words.Get("{0} deleted files may still be complete"), N(couldBeWhole)) +
                (lostPart > 0 ? ", " + string.Format(Words.Get("{0} have lost some data"), N(lostPart)) : "") +
                (others > 0 ? ", " + string.Format(Words.Get("{0} may have copies in a restore point"), N(others)) : "") +
                (sources.Any(s => s.Free != null) ? ", " + string.Format(Words.Get("{0} found in free space"), N(carved)) +
                    (sources.Any(s => s.Free?.Stopped == true) ? " " + Words.Get("(search stopped early)") : "") : "") +
                (restored > 0 ? ", " + string.Format(Words.Get("{0} restored"), N(restored)) : "") +
                (saved > 0 ? ", " + string.Format(Words.Get("{0} saved in part"), N(saved)) : "") + ". " +
                (fromPoints > 0
                    ? string.Format(Words.Get("Checked: {0} complete ({1}; {2} of them from restore points), {3} partial, {4} cannot be checked, {5} unavailable."), whole, Format.Bytes(wholeBytes), N(fromPoints), partly, maybe, gone)
                    : string.Format(Words.Get("Checked: {0} complete ({1}), {2} partial, {3} cannot be checked, {4} unavailable."), whole, Format.Bytes(wholeBytes), partly, maybe, gone)) +
                " " + string.Format(Words.Get("{0} not checked yet"), N(Sum(files, RecoverStates.Open)));
        }

        /// <summary>Before these, no count is known and none is shown.</summary>
        bool BinRead => BinSources.Length > 0 && (_binTook != null || VisibleSources.Any(source => source.Bin.Items.Count > 0));
        bool Searched => _sources.Any(source => source.Search != null);

        void ShowFigures(bool bin, int[] files)
        {
            int all = files.Sum(), whole = Sum(files, RecoverStates.Complete) + files[(int)RecoverState.Restored];
            if (bin)
            {
                var items = VisibleSources.SelectMany(source => source.Bin.Items.Where(item => item.Present && source.Includes(item.Original))).ToList();
                bool looked = BinRead;
                _whole.Caption = Words.Get("In the Recycle Bin");
                _whole.Show(looked ? ToolList.Count(items.Count, "item", "items") : Format.Unknown, items.Count > 0 ? Words.Get("ready to restore") : null, items.Count > 0 ? "Success" : "Text");
                _whole.Picture.Clear();
                _part.Caption = Words.Get("Size");
                string drives = string.Join(", ", VisibleSources.Select(s => s.Volume.Root.TrimEnd('\\')));
                _part.Show(looked ? Format.Bytes(items.Sum(item => item.Size)) : Format.Unknown, items.Count == 0 ? null : string.Format(Words.Get("of {0}, used until the Recycle Bin is emptied"), drives) + "|" + drives);
                _open.Caption = Words.Get("Folders");
                _open.Show(looked ? items.Count(item => item.IsFolder).ToString("N0") : Format.Unknown);
                _open.Picture.Clear();
                return;
            }
            int partial = Sum(files, RecoverStates.Partial), open = Sum(files, RecoverStates.Open), rest = all - whole - partial - open;
            _whole.Caption = Words.Get("Complete");
            _whole.Show(whole.ToString("N0"), string.Format(Words.Get(all == 1 ? "of 1 file found" : "of {0} files found"), all.ToString("N0")), whole > 0 ? "Success" : "Text",
                Words.Get("Read from the drive in full, and nothing is missing. Click to list only these."));
            _whole.Picture.Squares((whole, SignMark.Full, "Success"), (partial, SignMark.Part, "Warning"), (files[(int)RecoverState.CannotCheck], SignMark.Dot, "Warning"), (rest - files[(int)RecoverState.CannotCheck], SignMark.Cross, "Muted"), (open, SignMark.Empty, "Muted"));
            _part.Caption = Words.Get("Partial");
            _part.Show(partial.ToString("N0"), partial == 0 ? null : Words.Get("part of each file is lost"), partial > 0 ? "Warning" : "Text",
                Words.Get("What is left of them can be saved in a separate folder. Click to list only these."));
            _open.Caption = Words.Get("Not checked yet");
            _open.Show(open.ToString("N0"), rest == 0 ? null : string.Format(Words.Get("{0} overwritten or not verified"), rest.ToString("N0")), tip: Words.Get("They are read while you look at the list. Click to list only these."));
        }

        /// <summary>Why nothing can be restored right now; null: it can.</summary>
        string RestoreRefused() =>
            _scanStop != null || Work.Running ? Words.Get("Restoring waits until this search ends")
            : !_checkTask.IsCompleted ? Words.Get("Wait for the deleted file checks to finish.")
            : _work.IsCompleted ? null : Words.Get("Files are being restored");

        /// <summary>The line at the foot of the page: what is marked, and a button that says what it acts on.</summary>
        void ShowStrip(bool bin, int[] files)
        {
            var (marked, markedBytes, partial) = AllMarked();
            string N(int number) => number.ToString("N0");
            int canMark = 0, listedMarks = 0, complete = 0, markedComplete = 0, partly = 0;
            // everything that was found is listed: the drives have it counted (this runs with each click, and several times a second
            // while files are checked)
            bool counted = !bin && _listing.Entries.Length == files.Sum();
            if (counted)
            {
                canMark = Sum(files, RecoverStates.CanMark);
                complete = Sum(files, RecoverStates.Complete);
                partly = files[(int)RecoverState.Partly];
                foreach (var source in VisibleSources)
                {
                    listedMarks += source.Marked;
                    markedComplete += source.MarkedComplete;
                }
            }
            else foreach (long entry in _listing.Entries)
            {
                int source = (int)(entry >> 32), key = (int)entry;
                var row = source == Loose ? _listing.Loose[key] : null;
                var state = row?.State ?? _listing.Sources[source].StateOf(key);
                if (!RecoverStates.CanMark(state)) continue;
                canMark++;
                bool ticked = row != null ? row.Marked : _listing.Sources[source].IsMarked(key);
                if (ticked) listedMarks++;
                if (state == RecoverState.Partly) partly++;
                else if (RecoverStates.Complete(state))
                {
                    complete++;
                    if (ticked) markedComplete++;
                }
            }
            bool results = !bin && (HasSearch || _runs != null);
            ClearList.Visibility = MarkComplete.Visibility = results && FoundCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            MarkActions.Visibility = results || marked > 0 ? Visibility.Visible : Visibility.Collapsed;
            bool ready = _checkTask.IsCompleted && _scanStop == null && !Work.Running;
            MarkComplete.IsEnabled = ready && markedComplete < complete;
            ClearMarksBtn.IsEnabled = ready && marked > 0;
            MarkAll.IsEnabled = ready && canMark > 0;
            MarkAll.IsChecked = listedMarks == 0 ? false : listedMarks == canMark ? true : (bool?)null;
            int open = Sum(files, RecoverStates.Open), hidden = marked - listedMarks;
            string later = hidden > 0 ? string.Format(Words.Get(hidden == 1 ? "1 of them is hidden by the filters" : "{0} of them are hidden by the filters"), N(hidden))
                : marked > 0 && open > 0 && !bin ? string.Format(Words.Get(open == 1 ? "The file not checked yet can be restored later" : "The {0} files not checked yet can be restored later"), N(open)) : "";

            // With nothing marked the button acts on the complete files that are listed, or, with only partial files listed, on
            // those: the two are never restored in one go unasked.
            bool part = marked == 0 && !bin && StatePart.IsChecked == true;
            int count = marked > 0 ? marked : bin ? _shown.Count : part ? partly : complete;
            bool onlyPartial = part || marked > 0 && partial == marked;
            string Counted(string one, string many) => string.Format(Words.Get(count == 1 ? one : many), N(count));
            RestoreBtn.Content = bin ? marked > 0 ? Counted("Restore 1 marked item", "Restore {0} marked items") : Words.Get("Restore all")
                : onlyPartial ? count == 0 ? Words.Get("Save partial files…") : marked > 0 ? Counted("Save 1 marked partial file…", "Save {0} marked partial files…") : Counted("Save 1 partial file…", "Save {0} partial files…")
                : marked > 0 ? Counted("Restore 1 marked file…", "Restore {0} marked files…") : count == 0 ? Words.Get("Restore complete files…") : Counted("Restore 1 complete file…", "Restore all {0} complete files…");
            string refused = RestoreRefused();
            RestoreBtn.IsEnabled = refused == null && count > 0;
            RestoreBtn.ToolTip = refused ?? (bin ? Words.Get("Restore to the original location. If the name is already in use, the item stays in the Recycle Bin.")
                : onlyPartial ? string.Format(Words.Get("Save recoverable parts to \"{0}\" on another drive. A note lists what is missing from each file."), Recovery.NotCompleteFolder)
                : string.Format(Words.Get("Choose a folder on another drive. SpaceTide reads back each copy and saves complete files in the destination. " +
                                          "Files found in free space go in \"{0}\". " +
                                          "Partial files go in \"{1}\", unverified files in \"{2}\", " +
                                          "and earlier versions in \"{3}\"."),
                    Recovery.FoundFolder, Recovery.NotCompleteFolder, Recovery.NotCheckedFolder, Recovery.AsOfPointFolder));
            string where = refused ?? (_shown.Count == 0 && marked == 0 ? "" : bin ? Words.Get("Restored to where they were")
                : onlyPartial ? string.Format(Words.Get("Saved in a separate folder: {0}"), Recovery.NotCompleteFolder)
                : _sources.Length > 1 ? Words.Get("Saved to a drive that is not searched") : string.Format(Words.Get("Saved to a drive you choose, not {0}"), _sources[0].Volume.Root));
            // (what is not as the marks say comes before where they go; the button's own words name the place too)
            if (marked > 0) Marked.Show(ItemSymbol.Sign("IcUndo", "Text"), string.Format(Words.Get(bin ? marked == 1 ? "1 item marked" : "{0} items marked" : marked == 1 ? "1 file marked" : "{0} files marked"), N(marked)),
                refused == null && later.Length > 0 ? later : where, new Fact(Format.Bytes(markedBytes), Words.Get("On disk")));
            else Marked.Show(null, _shown.Count == 0 ? null : Words.Get("Nothing marked"), where);
            RestoreBtn.Visibility = _shown.Count > 0 || marked > 0 ? Visibility.Visible : Visibility.Collapsed;
            Strip.Visibility = !Work.Running && _checkTask.IsCompleted &&
                (results || RestoreBtn.Visibility == Visibility.Visible)
                    ? Visibility.Visible : Visibility.Collapsed;

            int unchecked_ = bin ? 0 : List.SelectedItems.Cast<RecoverRow>().Count(r => r.State == RecoverState.NotChecked);
            bool checking = !_checkTask.IsCompleted;
            CheckBtn.Visibility = unchecked_ > 0 ? Visibility.Visible : Visibility.Collapsed;
            CheckBtn.Content = checking ? Words.Get("Check selected first") : string.Format(Words.Get("Check {0} selected"), N(unchecked_));
            CheckBtn.IsEnabled = unchecked_ > 0 && CanStartCheck && (_checking?.IsCancellationRequested != true || !checking);
        }
    }
}
