using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Looking for deleted files: one drive or several at once, each with its line in the panel "Drives searched".
    public partial class RecoverView
    {
        RecoverySource[] _locations, _driveChoices;
        RecoverySource[] BinSources => _locations ?? _sources;
        RecoverySource[] TabSources => ShowBin.IsChecked == true ? BinSources : _sources;
        IEnumerable<RecoverySource> VisibleSources => TabSources.Where(OnResultDrive);
        string _resultDrive;
        bool OnResultDrive(RecoverySource source) => _resultDrive == null || source.Volume.Root == _resultDrive;
        CancellationTokenSource _scanStop;
        // the Pause of the search for deleted files: its readers wait before their next part of the drive
        WorkPause _searchPause;
        DriveSearch[] _runs;
        RecoverySource.OpenDrive _openDrive = DeletedSearch.Open;
        TimeSpan? _searchTook, _binTook;

        void SetDriveChoices()
        {
            var sources = TabSources;
            if (_driveChoices == sources) return;
            _driveChoices = sources;
            if (!sources.Any(s => s.Volume.Root == _resultDrive)) _resultDrive = null;
            DriveFilter.Choices.Clear();
            foreach (string root in new string[] { null }.Concat(sources.Select(s => s.Volume.Root)))
            {
                var choice = new RadioButton { Content = root ?? Words.Get("All drives"), Tag = root, IsChecked = root == _resultDrive };
                DriveFilter.Choices.Add(choice);
                choice.Checked += (s, e) => { _resultDrive = root; if (_ready) Rebuild(); };
            }
            DriveFilter.Visibility = sources.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        void ChooseResultDrive(string root)
        {
            var choice = DriveFilter.Choices.FirstOrDefault(b => (string)b.Tag == root);
            if (choice != null) choice.IsChecked = true;
        }

        void ShowDriveFiles(string root)
        {
            ShowDeleted.IsChecked = true;
            ChooseResultDrive(root);
        }

        // ------------------------------------------------------------------ the search

        async void Find_Click(object sender, RoutedEventArgs e)
        {
            if (_demo || !FindBtn.IsEnabled || ShowDeleted.IsChecked != true) return;
            if (!Elevation.IsAdministrator) { _main.RequestElevation(); return; }
            if (_sources.Any(s => s.Marked > 0) && !MayClear()) return;
            await (_work = FindFiles());
            UpdateWriteHold();   // a search that ended while another page was shown lets go of its drives
        }

        async void ClearList_Click(object sender, RoutedEventArgs e)
        {
            if (!ClearList.IsEnabled || ShowDeleted.IsChecked != true || FoundCount == 0 ||
                !ToolList.ConfirmClear(this, _sources.Sum(source => source.Marked))) return;
            await ClearResults();
        }

        async Task ClearResults()
        {
            // Keep the selected locations, their Recycle Bin items and the write protection until leaving Recover.
            bool release = _sources.Any(s => s.Search?.Files.Count >= 100000 || s.Free?.Count >= 100000 || s.Outcomes.Count >= 100000);
            _work = DropSearch();
            if (!_work.IsCompleted) UpdateBar();
            await _work;
            if (_detached) return;
            _sources = _locations ?? _sources;
            _runs = null;
            _resultDrive = null;
            _driveChoices = null;
            _help = null;
            _searchTook = null;
            DropSaved();
            _checkFilterDirty = false;
            ShowDriveRows();
            ClearFilters();
            // A cleared scan can be larger than the heap at the last idle check. Collect after the rows detach.
            if (release) _main.TidyUpLater();
        }

        // Filters can hide real results, including marked files. Count the entire search.
        int FoundCount => _sources.Sum(source => source.Candidates.Count + source.Gone.Count + (source.Free?.Count ?? 0));

        bool MayClear()
        {
            int found = FoundCount, marked = _sources.Sum(source => source.Marked);
            if (found == 0) return true;
            string files = ToolList.Count(found, "file", "files");
            return Dialogs.Confirm(Window.GetWindow(this), Words.Get("Clear list"),
                (marked == 0 ? string.Format(Words.Get("The list of {0} will be cleared."), files)
                    : string.Format(Words.Get("The list of {0} and your {1} will be cleared. Restore the marked files first if you still need them."), files, ToolList.Count(marked, "mark", "marks"))),
                Words.Get("Clear list"));
        }

        async Task<bool> FindFiles()
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _scanStop = stop;
            _searchPause = new WorkPause();
            DropSaved();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var turn = _main.ScheduleWork("recover", string.Format(Words.Get("Find deleted files in {0}"), Words.Label(_target)), stop.Token, pause: _searchPause);
            turn.WorksOn = _target;
            Locations.IsEnabled = false;
            Strip.Visibility = Visibility.Collapsed;
            Work.Begin(Words.Get("Looking for deleted files"), StopSearchAndChecks, _searchPause);
            UpdateRecoveryActivity();
            UpdateFreeSpaceButton();
            // before anything of SpaceTide's own is written (this search's own history entry included)
            var held = _writeHold;
            _heldRoots = (_locations ?? _sources).Where(source => source.Volume != null).Select(source => source.Volume.Root).ToList();
            _writeHold = AppData.HoldWrites(_heldRoots);
            Settings.Current.WaitForSave();
            held?.Dispose();
            using var history = new ScanHistory.BackgroundRun("Look for deleted files", _target);
            try
            {
                if (turn.Waiting) Work.Report(Words.Get("Waiting for other work to finish"), -1);
                if (!await turn.Ready) { await history.FinishAsync("Stopped", "Removed from queue."); return false; }
                UpdateRecoveryActivity();
                if (!_checkTask.IsCompleted) Work.Report(Words.Get("Finishing the current file check before searching…"), -1);
                await DropSearch(stop.Token);
                if (_detached) return false;
                if (stop.IsCancellationRequested) { await history.FinishAsync("Stopped", "Search stopped before it began"); return false; }
                await SearchDrives(_locations ?? _sources, stop);
                int failed = _runs.Count(r => r.Error != null);
                await history.FinishAsync(stop.IsCancellationRequested ? "Stopped" : failed == _runs.Length ? "Failed" : failed > 0 ? "Partial" : "Completed",
                    string.Join(Environment.NewLine, _runs.Select(r => r.Source.Volume.Root + "  " +
                        (r.Error ?? (r.Source.Search == null ? "Stopped" : $"{r.Source.Candidates.Count + r.Source.Gone.Count:N0} files")))));
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { await history.FinishAsync("Stopped", "Search stopped."); }
            catch (Exception ex) { await history.FinishAsync("Failed", ex.Message); throw; }
            finally
            {
                // A check can still be returning from a drive read after discovery or its queue entry ends.
                try { if (stop.IsCancellationRequested) await _checkTask; }
                finally
                {
                    _searchTook = _searchPause.Without(clock.Elapsed);
                    _scanStop = null;
                    _searchPause = null;
                    Work.End();
                    // Discovery and the file checks it starts share one place in Tasks, even
                    // when one drive is already being checked while another is still reading.
                    if (_checkTask.IsCompleted) turn.Dispose();
                    else _checkTurn = turn;
                    _scanResultsReady = false;
                    if (!_detached)
                    {
                        UpdateBar();
                        _ = Dispatcher.BeginInvoke(new Action(() => { ShowEmpty(); UpdateBar(); }), DispatcherPriority.Background);
                    }
                }
            }
            return !stop.IsCancellationRequested && !_detached;
        }

        async Task SearchDrives(RecoverySource[] locations, CancellationTokenSource stop)
        {
            // Workers own their search handles and arrays until the whole drive is ready for browsing.
            _automaticChecks = true;
            _sources = locations.ToArray();
            _scanResultsReady = true;
            _runs = locations.Select(s => new DriveSearch(new RecoverySource(s.Volume, s.Paths))).ToArray();
            ShowDriveRows();
            Rebuild();
            RefreshScan();
            UpdateRecoveryActivity();
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += (s, e) =>
            {
                if (_detached) return;
                RefreshScan();
                UpdateRecoveryActivity();
            };
            timer.Start();
            async Task One(int index)
            {
                var run = _runs[index];
                var pause = _searchPause;
                run.Progress.Read.Pause = pause;
                run.Error = await Task.Run(() => WorkPause.Run(pause, () => run.Source.Look(stop.Token, run.Progress, _openDrive)));
                run.Done = true;
                if (_detached) { run.Source.ClearSearch(); return; }
                _sources[index] = run.Source;
                UpdateRecoveryActivity();
                if (_automaticChecks && run.Source.Search != null) StartSourceChecks(run.Source);
                // Coalesce simultaneous drive completions on the same tick as the counters.
                _resultsChanged |= OnResultDrive(run.Source);
            }
            try { await Task.WhenAll(Enumerable.Range(0, locations.Length).Select(One)); }
            finally { timer.Stop(); }
            if (_detached) return;
            RefreshScan();
        }

        bool _resultsChanged, _scanResultsReady;

        void RefreshScan()
        {
            foreach (var run in _runs)
            {
                ShowDriveStep(run);
                int version = Volatile.Read(ref run.Progress.Version);
                if (version == run.Version) continue;
                run.Version = version;
                _resultsChanged |= OnResultDrive(run.Source) && _shown.Count < Preview;
            }
            int ready = _runs.Count(r => r.Done && r.Source.Search != null), finished = _runs.Count(r => r.Done), failed = _runs.Count(r => r.Error != null);
            bool one = _runs.Length == 1;
            ScanTotals.Text = finished == _runs.Length
                ? (one ? string.Format(Words.Get("{0} of 1 drive searched"), ready) : string.Format(Words.Get("{0} of {1} drives searched"), ready, _runs.Length)) +
                  (failed > 0 ? ", " + string.Format(Words.Get("{0} failed"), failed) : "") +
                  (finished > ready + failed ? ", " + string.Format(Words.Get("{0} stopped"), finished - ready - failed) : "")
                : one ? "" : string.Format(Words.Get("{0} of {1} drives finished"), finished, _runs.Length);
            // (one drive that was searched says so in its own line)
            _oneSearched = one && ready == 1;
            ShowScanLine();
            ScanTotals.SetResourceReference(TextBlock.ForegroundProperty, failed > 0 ? "Text" : "Text2");
            ShowScanWork(finished);
            ShowDriveNotes();
            if (_resultsChanged && ShowDeleted.IsChecked == true) RefreshLiveRows();
            _resultsChanged = false;
        }

        bool _oneSearched;

        void ShowScanLine()
        {
            if (_oneSearched && _runs?.Length == 1) ScanTotals.Text = !ScanFolded ? ""
                : _runs[0].Source.Volume.DisplayNameIn(Words.Get) + ", " + ToolList.Count(FoundCount, "file", "files");
        }

        /// <summary>The same as one line at the foot of the page: how far all drives are together.</summary>
        void ShowScanWork(int finished)
        {
            if (!Work.Running || _scanStop == null) return;
            if (_scanStop.IsCancellationRequested) { Work.Stopping(); return; }
            var (step, share, found) = Reached(finished);
            Work.Report(step, share, found, _runs.Length == 1 && _runs[0].Progress.LatestName is string latest ? latest : null);
        }

        (string Step, double Share, string Found) Reached(int finished)
        {
            double share = _runs.Average(run => run.Done ? 1 : Math.Max(0, run.Progress.Fraction));
            long records = _runs.Sum(run => Interlocked.Read(ref run.Progress.Read.Files));
            return (_runs.Length == 1 ? _runs[0].Phase.Text : string.Format(Words.Get("{0} of {1} drives finished"), finished, _runs.Length),
                share > 0 && _runs.All(run => run.Done || run.Progress.Fraction >= 0) ? share : -1, Words.Get("Records read on drive") + "  " + records.ToString("N0"));
        }

        void UpdateRecoveryActivity()
        {
            if (_detached) return;
            bool searching = _scanResultsReady && _runs != null;
            int remaining = searching ? _runs.Count(r => !r.Done) : 0;
            int checking = _sources.Count(s => !s.CheckTask.IsCompleted);
            string detail = _scanStop != null ? Words.Get("Searching for deleted files") : null;
            var (step, share, found) = searching ? Reached(_runs.Length - remaining) : (null, -1, null);
            _main.ShowToolActivity(this, "recover", detail, StopSearchAndChecks, _scanStop?.IsCancellationRequested == true,
                recoveryDrives: remaining + checking, stopLabel: Words.Get(StopSearchLabel), pause: detail != null ? _searchPause : null,
                fraction: share, done: found, now: step);
        }

        const string StopSearchLabel = "Stop search and checks";

        void StopSearchAndChecks()
        {
            _scanStop?.Cancel();
            _searchPause?.Set(false);
            if (Work.Running) Work.Stopping();
            StopChecks();
            UpdateRecoveryActivity();
            if (_scanResultsReady) RefreshScan();
        }

        // ------------------------------------------------------------------ the panel "Drives searched"

        const string SplitChoice = "recover.parts";     // beside the widths of the columns: the height of the panel
        const double RowHeight = 27;
        double _scanHeight;                             // as dragged; 0: as high as its lines
        bool? _scanFolded;                              // as the user folded it; null: by the room there is

        void LoadParts() => ColumnFit.Load(SplitChoice).TryGetValue("height", out _scanHeight);

        void KeepParts()
        {
            var parts = new Dictionary<string, double>();
            if (_scanHeight > 0) parts["height"] = _scanHeight;
            ColumnFit.Save(SplitChoice, parts);
        }

        static readonly GridLength[] DriveColumns = { new GridLength(1.25, GridUnitType.Star), new GridLength(92), new GridLength(1.25, GridUnitType.Star), new GridLength(1.45, GridUnitType.Star), new GridLength(1.2, GridUnitType.Star) };

        DriveSearch[] _driveRows = Array.Empty<DriveSearch>();
        double _recordsWidth;

        /// <summary>The lines of the panel: the drives of the search, or before one those it would read.</summary>
        void ShowDriveRows()
        {
            ScanTitle.Text = Words.Get(_runs == null ? "Drives" : "Drives searched");
            _driveRows = _runs ?? _sources.Select(source => new DriveSearch(source)).ToArray();
            DriveProgress.RowDefinitions.Clear();
            DriveProgress.Children.Clear();
            foreach (var row in _driveRows)
            {
                row.AddTo(DriveProgress, ShowDriveFiles);
                if (_runs == null) row.ShowIdle();
            }
            if (_runs == null) ScanTotals.Text = "";
            ShowDriveNotes();
            PlaceScan();
        }

        void ShowDriveNotes()
        {
            var notes = new List<(string Text, bool Warns)>();
            if (_runs == null)
            {
                bool one = _sources.Length == 1;
                if (_sources.Any(s => s.ErasesDeleted == false)) notes.Add((Words.Get("A hard disk keeps deleted data until it is overwritten."), false));
                foreach (var source in _sources.Where(s => s.ErasesDeleted == true))
                    notes.Add((one ? Words.Get("An SSD can erase deleted data within seconds.") : string.Format(Words.Get("An SSD such as {0} can erase deleted data within seconds."), source.Volume.Root), true));
            }
            else
            {
                // (the drives without one share a line: with many drives there would be as many lines that say nothing)
                var without = _runs.Where(run => run.Error == null && run.Source.Volume.IsNtfs && run.Source.Search?.Points.Points.Count == 0).ToArray();
                foreach (var run in _runs)
                {
                    if (run.Error != null) notes.Add((string.Format(Words.Get("{0} could not be searched: {1} Check the drive, then look for deleted files again."), run.Source.Volume.Root, run.Error.TrimEnd('.') + "."), true));
                    else if ((_runs.Length == 1 || !without.Contains(run)) && PointsNote(run.Source) is string points) notes.Add((_runs.Length == 1 ? points : run.Source.Volume.Root + "  " + points, false));
                }
                if (_runs.Length > 1 && without.Length > 0)
                    notes.Add((string.Format(Words.Get("No restore points were found for {0}."), string.Join(", ", without.Select(run => run.Source.Volume.Root.TrimEnd('\\')))), false));
            }
            string all = string.Join("\n", notes.Select(note => note.Text));
            if ((string)DriveNotes.Tag == all) return;
            DriveNotes.Tag = all;
            DriveNotes.Children.Clear();
            foreach (var (text, warns) in notes)
            {
                var sign = V.Icon(warns ? "IcAlert" : "IcInfo", 13, V.Res(warns ? "Warning" : "Text2"));
                sign.VerticalAlignment = VerticalAlignment.Top;
                sign.Margin = V.Space(0, 2, 8, 0);
                var words = V.Text(text, brush: V.Res("Text2"));
                words.TextWrapping = TextWrapping.Wrap;
                DockPanel.SetDock(sign, Dock.Left);
                DriveNotes.Children.Add(new DockPanel { Margin = V.Space(0, 4, 0, 3), Children = { sign, words } });
            }
            PlaceScan();
        }

        // the panel is as high as its notes need, which is known once they are laid out
        void DriveNotes_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_scanHeight <= 0 && e.HeightChanged) PlaceScan();
        }

        void SideParts_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_detailed != null && e.WidthChanged)
            {
                ShowFacts(_detailed);
                PlaceDamage();
            }
            PlaceScan();
        }

        void ResultsArea_SizeChanged(object sender, SizeChangedEventArgs e) => PlaceScan();

        bool ScanFolded => _scanFolded ?? ResultsArea.ActualHeight < 400;

        void PlaceScan()
        {
            double room = ResultsArea.ActualHeight, width = ResultsArea.ActualWidth;
            bool shown = ShowDeleted.IsChecked == true && _runs != null && _driveRows.Length > 0 && room > 0;
            bool folded = ScanFolded, open = shown && !folded;
            ScanPanel.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            ScanTable.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
            ScanSplitter.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            ScanHead.BorderThickness = new Thickness(0, open ? 0 : 1, 0, 0);
            ScanChevron.Data = Visuals.Icon(folded ? "IcChevronRight" : "IcChevronDown");
            string action = Words.Get(folded ? "Show drive details" : "Hide drive details");
            System.Windows.Automation.AutomationProperties.SetName(ScanDetails, action);
            ScanDetails.ToolTip = action;
            PlaceCheckProgress();
            ShowScanLine();
            if (!open)
            {
                ScanRow.MinHeight = 0;
                ScanRow.Height = GridLength.Auto;
            }
            else
            {
                double notes = 0;
                foreach (FrameworkElement note in DriveNotes.Children) notes += Math.Max(24, note.ActualHeight + 7);
                double lines = 34 + 26 + 10 + _driveRows.Length * RowHeight + notes;
                // (no scroll bar where all of it fits: it would make the notes narrower and so longer, the panel higher for them,
                // the bar go again, and so on without an end)
                DriveScroll.VerticalScrollBarVisibility = _scanHeight <= 0 && lines <= room * 0.45 ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto;
                ScanRow.MinHeight = 34 + 26 + RowHeight;
                // Aim for two whole drives above the last note, even in a short window.
                double usual = Math.Max(room * 0.45, Math.Min(room * 0.6, 34 + 26 + 10 + 2 * RowHeight + notes));
                if (!ScanSplitter.IsDragging)
                    ScanRow.Height = new GridLength(Math.Max(ScanRow.MinHeight,
                        _scanHeight > 0 ? Math.Min(_scanHeight, room * 0.75) : Math.Min(lines, usual)));
            }
            // in a narrow window the last columns give way
            foreach (var grid in new[] { DriveHeadings, DriveProgress })
            {
                if (grid.ColumnDefinitions.Count == 0) foreach (var _ in DriveColumns) grid.ColumnDefinitions.Add(new ColumnDefinition());
                // Keep room for the file count alongside the meter, within the space of a narrow pane.
                grid.ColumnDefinitions[1].MinWidth = Math.Min(_recordsWidth, width * 0.24);
                grid.ColumnDefinitions[3].MinWidth = _runs == null ? 0 : Math.Min(232, width * 0.42);
                for (int c = 0; c < DriveColumns.Length; c++)
                    grid.ColumnDefinitions[c].Width = c == 4 && (width < 620 || _runs == null) || c == 3 && _runs == null ? new GridLength(0) : DriveColumns[c];
            }
            if (DriveHeadings.Children.Count > 0) return;
            string[] heads = { "Drive", "Records read on drive", "Current step", "Step progress", "Latest file" };
            for (int c = 0; c < heads.Length; c++)
            {
                var head = V.Text(Words.Get(heads[c]), brush: V.Res("Text2"));
                head.VerticalAlignment = VerticalAlignment.Center;
                head.TextTrimming = TextTrimming.CharacterEllipsis;
                if (c == 1) { head.HorizontalAlignment = HorizontalAlignment.Right; head.ToolTip = head.Text; }
                head.Margin = V.Space(left: c == 0 ? 21 : 18);
                Grid.SetColumn(head, c);
                DriveHeadings.Children.Add(head);
                if (c == 1)
                {
                    head.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    _recordsWidth = Math.Ceiling(head.DesiredSize.Width) + 2;
                    DriveHeadings.ColumnDefinitions[c].MinWidth = DriveProgress.ColumnDefinitions[c].MinWidth = Math.Min(_recordsWidth, width * 0.24);
                }
            }
        }

        void ScanDetails_Click(object sender, RoutedEventArgs e)
        {
            _scanFolded = !ScanFolded;
            PlaceScan();
            UpdateBar();
        }

        void ScanSplitter_DragStarted(object sender, System.Windows.Controls.Primitives.DragStartedEventArgs e) => _scanHeight = ScanRow.ActualHeight;

        void ScanSplitter_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e) => ScanDragged();

        void ScanSplitter_KeyUp(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Up || e.Key == System.Windows.Input.Key.Down) ScanDragged();
        }

        void ScanDragged()
        {
            _scanHeight = ScanRow.ActualHeight;
            KeepParts();
        }

        void ScanSplitter_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _scanHeight = 0;
            KeepParts();
            PlaceScan();
        }

        sealed class DriveSearch
        {
            internal readonly RecoverySource Source;
            internal readonly DeletedSearchProgress Progress;
            internal readonly TextBlock Phase = Cell(), Latest = Cell(18);
            internal Button DriveButton;
            readonly TextBlock _count = Cell(0, "Text", FontWeights.SemiBold), _percent = Cell(10, "Text", FontWeights.SemiBold);
            readonly ProgressBar _bar = new ProgressBar { Maximum = 1, VerticalAlignment = VerticalAlignment.Center };
            readonly System.Windows.Shapes.Path _icon = V.Icon("IcDrive", 13, V.Res("Text2"));
            internal bool Done;
            internal string Error;
            internal int Version;

            static TextBlock Cell(int left = 18, string ink = "Text2", FontWeight? weight = null)
            {
                var text = V.Text("", brush: V.Res(ink), weight: weight);
                text.VerticalAlignment = VerticalAlignment.Center;
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                text.Margin = V.Space(left: left);
                return text;
            }

            internal DriveSearch(RecoverySource source)
            {
                Source = source;
                Progress = new DeletedSearchProgress(source.WholeDrive);
            }

            internal void AddTo(Grid table, Action<string> showFiles)
            {
                int row = table.RowDefinitions.Count;
                table.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RowHeight) });
                void Put(FrameworkElement element, int column)
                {
                    Grid.SetRow(element, row);
                    Grid.SetColumn(element, column);
                    table.Children.Add(element);
                }
                _icon.Margin = V.Space(right: 8);
                var name = V.Text(Source.Volume.DisplayNameIn(Words.Get), weight: FontWeights.SemiBold);
                var letter = V.Text(DriveRoom.Short(Source.Volume), weight: FontWeights.SemiBold);
                letter.FlowDirection = FlowDirection.LeftToRight;
                letter.TextTrimming = TextTrimming.CharacterEllipsis;
                letter.VerticalAlignment = VerticalAlignment.Center;
                name.VerticalAlignment = VerticalAlignment.Center;
                OneLine.SetDrop(name, 1);
                OneLine.SetInstead(letter, 1);
                DriveButton = new Button
                {
                    Content = new OneLine { Children = { _icon, name, letter } }, Style = V.StyleOf("LinkButton"), HorizontalContentAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center, ToolTip = string.Format(Words.Get("Show files from {0}"), Source.Volume.DisplayNameIn(Words.Get)),
                };
                System.Windows.Automation.AutomationProperties.SetName(DriveButton, (string)DriveButton.ToolTip);
                DriveButton.SetResourceReference(Control.ForegroundProperty, "Text");
                DriveButton.Click += (s, e) => showFiles(Source.Volume.Root);
                Put(DriveButton, 0);
                _count.HorizontalAlignment = HorizontalAlignment.Right;
                Put(_count, 1);
                Put(Phase, 2);
                // A wider count must never shorten the track and make the fill go backwards.
                var step = new Grid { Margin = V.Space(left: 18), VerticalAlignment = VerticalAlignment.Center };
                step.ColumnDefinitions.Add(new ColumnDefinition { MaxWidth = 64 });
                step.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
                Grid.SetColumn(_percent, 1);
                step.Children.Add(_bar);
                step.Children.Add(_percent);
                Put(step, 3);
                Latest.FlowDirection = FlowDirection.LeftToRight;
                Put(Latest, 4);
            }

            internal void ShowIdle()
            {
                _count.Text = Format.Unknown;
                Phase.Text = Words.Get("Not searched yet");
            }

            internal void Show(bool paused = false, bool stopped = false)
            {
                var read = Progress.Read;
                bool ready = Done && Source.Search != null;
                int total = ready ? Source.Candidates.Count + Source.Gone.Count : 0;
                bool checking = ready && !Source.CheckTask.IsCompleted, complete = ready && Source.CheckedCount == total && !checking;
                bool empty = ready && total == 0 && !(Source.Free?.Count > 0);
                Phase.Text = empty ? Words.Get("No matching files") : ready ? checking ? Words.Get(stopped ? "Stopping…" : paused ? "File checks paused" : "Checking files")
                                   : complete && total > 0 ? Words.Get("Files checked") : Words.Get(stopped && !complete ? "Stopped" : "Ready to browse")
                                   : Done ? Words.Get(Error != null ? "Failed" : "Stopped") : Words.Get(read.Phase);
                Phase.SetResourceReference(TextBlock.ForegroundProperty, complete ? "Success" : Error != null ? "Text" : "Text2");
                Phase.ToolTip = ready && total > 0 ? string.Format(Words.Get("{0} of {1} files checked. Click the drive to browse."), Source.CheckedCount.ToString("N0"), total.ToString("N0")) : Error ?? Phase.Text;
                _icon.Data = Visuals.Icon(complete ? "IcCheck" : Error != null ? "IcAlert" : "IcDrive");
                _icon.Fill = V.Res(complete ? "Success" : Error != null ? "Warning" : "Text2");

                double fraction = ready ? total > 0 ? Source.CheckedCount / (double)total : 1 : Progress.Fraction;
                long folders = Interlocked.Read(ref read.Dirs);
                _bar.Visibility = Done && (!ready || total == 0) ? Visibility.Hidden : Visibility.Visible;
                Loading.SetHeld(_bar, ready ? !checking || paused || stopped : read.Pause?.Paused == true);
                _bar.IsIndeterminate = !Done && fraction < 0;
                _bar.Value = Math.Max(0, fraction);
                _percent.Text = ready && total > 0 ? string.Format(Words.Get("{0} of {1}"), Source.CheckedCount.ToString("N0"), total.ToString("N0")) : Done || fraction < 0 ? "" : Format.Percent(fraction, 0);
                _bar.ToolTip = ready ? Phase.ToolTip : folders > 0 ? string.Format(Words.Get("{0} folders read"), folders.ToString("N0")) : Phase.Text;
                if (!Done && read.Phase == DeletedSearchProgress.IndexPhase && fraction > 0 && fraction < 1)
                {
                    long bytes = Interlocked.Read(ref read.BytesRead);
                    double elapsed = read.DriveElapsed.TotalSeconds;
                    if (elapsed >= 2 && fraction >= .02 && read.Pause?.Paused != true)
                    {
                        var left = TimeSpan.FromSeconds(elapsed * (1 - fraction) / fraction);
                        Phase.Text = string.Format(Words.Get("Records (about {0} left)"), Format.Duration(left));
                    }
                    Phase.ToolTip = _bar.ToolTip = string.Format(Words.Get("Reading index records ({0} of {1}). " +
                        "The estimate covers this step only. SpaceTide checks the files after reading the index."), Format.Bytes(bytes), Format.Bytes(Interlocked.Read(ref read.BytesToRead)));
                }
                _percent.ToolTip = _bar.ToolTip;
                _count.Text = Interlocked.Read(ref read.Files).ToString("N0");
                Latest.Text = !ready ? Progress.LatestName ?? Format.Unknown
                    : Source.LastChecked == -1 ? Format.Unknown : NameOf(Source, Source.LastChecked);
                Latest.ToolTip = Latest.Text;
            }
        }
    }
}
