using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The long search: every free cluster of the drive is read for files that lie there whole.  It finds what has no record
    // left - without names - and takes as long as reading the free space takes.  It can be stopped, and keeps what it found
    // until then.
    public partial class RecoverView
    {
        CancellationTokenSource _freeStop;
        SpaceSearch _space;             // what the page shows of the running search

        async void Lost_Click(object sender, RoutedEventArgs e)
        {
            if (_demo || !LostBtn.IsEnabled || !CanStartFree || ShowDeleted.IsChecked != true) return;
            if (!MayRead) { _main.RequestElevation(); return; }
            if (FreeSources.Any(s => s.Free != null && s.Marked > 0) && !Dialogs.Confirm(Window.GetWindow(this), Words.Get("Search again?"),
                Words.Get("Search free space"), Words.Get("Search again"))) return;
            await RunFreeSpace();
        }

        async Task RunFreeSpace()
        {
            Locations.IsEnabled = false;
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            try
            {
                _freeStop = stop;
                DropSaved();
                _work = PrepareFreeSpace(stop);
                UpdateBar();
                await _work;
            }
            finally
            {
                _freeStop = null;
                if (!_detached)
                {
                    Locations.IsEnabled = true;
                    UpdateBar();
                    UpdateWriteHold();
                }
            }
        }

        // The allocation map is part of the file-record search. A first free-space
        // search includes that step and must honour Stop during either stage.
        bool CanStartFree => HasSearch ? FreeSources.Any() : _sources.Any(s => s.WholeDrive && OnResultDrive(s));

        async Task PrepareFreeSpace(CancellationTokenSource stop)
        {
            if (!HasSearch)
            {
                if (!await FindFiles()) return;
                await _checkTask;
                if (!_automaticChecks || _detached || stop.IsCancellationRequested || !FreeSources.Any()) return;
            }
            await FindFreeSpace(stop);
        }

        IEnumerable<RecoverySource> FreeSources => _sources.Where(s => s.Search != null && s.WholeDrive && OnResultDrive(s) &&
            (_locations == null || _locations.Any(l => l.WholeDrive && l.Volume.Root == s.Volume.Root)));

        void UpdateFreeSpaceButton()
        {
            bool deleted = ShowDeleted.IsChecked == true;
            bool results = deleted && (HasSearch || _runs != null);
            bool initial = deleted && !results && AtStart && _sources.Length > 0;
            bool idle = !_switching && _checkTask.IsCompleted && _work.IsCompleted && _scanStop == null && _freeStop == null;
            var host = results ? (Panel)ScanActions : InitialSearch;
            if (FindBtn.Parent != host)
            {
                host.Children.Add(PageBar.Free(FindBtn));
                host.Children.Add(PageBar.Free(LostBtn));
                string label = Words.Get(results ? "Rescan for deleted files" : "Look for deleted files");
                ScanLabel.Text = label;
                System.Windows.Automation.AutomationProperties.SetName(FindBtn, label);
                FindBtn.Style = V.StyleOf(results ? "ScanAction" : "Primary");
                LostBtn.Style = V.StyleOf("ScanAction");
            }
            InitialSearch.Visibility = initial ? Visibility.Visible : Visibility.Collapsed;
            ScanActions.Visibility = results ? Visibility.Visible : Visibility.Collapsed;
            FindBtn.IsEnabled = (initial || results) && idle;
            bool wholeDrive = (initial || results) && CanStartFree;
            LostBtn.Visibility = wholeDrive ? Visibility.Visible : Visibility.Collapsed;
            LostBtn.IsEnabled = wholeDrive && idle;
            LostBtn.ToolTip = HasSearch
                ? string.Format(Words.Get("{0} then reads the unused part of the drive for files that have lost their name."), Words.Get("Search free space"))
                : Words.Get("Checks file records first, then searches unused space on a whole drive for files without names or folders.");
            ClearList.IsEnabled = results && idle && FoundCount > 0;
            Locations.IsEnabled = idle;
        }

        async Task FindFreeSpace(CancellationTokenSource stop)
        {
            var sources = FreeSources.ToArray();
            using var turn = _main.ScheduleWork("recover", string.Format(Words.Get("Search free space on {0}"), Words.Label(_target)), stop.Token);
            turn.WorksOn = _target;
            if (turn.Waiting)
            {
                Strip.Visibility = Visibility.Collapsed;
                Work.Begin(Words.Get("Search free space"), stop.Cancel);
                Work.Report(Words.Get("Waiting for other work to finish"), -1);
                try { if (!await turn.Ready) return; }
                finally { Work.End(); }
            }
            if (stop.IsCancellationRequested) return;
            var problems = new List<string>();
            foreach (var source in sources)
            {
                if (stop.IsCancellationRequested) break;
                try { await SearchFreeSpace(source, stop); }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { problems.Add(source.Volume.Root + ": " + ex.Message); }
            }
            // (said when all drives are done and the turn is over: neither the next drive nor the next task waits for the answer)
            turn.Dispose();
            if (problems.Count > 0 && !_detached) Dialogs.Error(Window.GetWindow(this), Words.Get("Free space could not be searched"), string.Join("\n", problems));
        }

        async Task SearchFreeSpace(RecoverySource source, CancellationTokenSource stop)
        {
            var found = source.Search;
            var volume = source.Volume;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long shown = 0, marked = 0;
            string title = string.Format(Words.Get("Searching the free space of {0}"), volume.Root);
            var pause = new WorkPause();
            var activity = _main.StartActivity("recover", title, stop.Cancel, pause);
            Strip.Visibility = Visibility.Collapsed;
            Work.Begin(title, stop.Cancel, pause);
            using var stopping = stop.Token.Register(() =>
            {
                activity.SetStopping(true);
                Work.Stopping();
            });
            // the drive from its first cluster to its last: filled as far as the search has come, with a mark where each file was found
            var bar = activity.AddDriveMap(out var latest);
            long firstCluster = found.FirstCluster, clusters = Math.Max(1, found.EndCluster - found.FirstCluster);
            _space = new SpaceSearch(volume, clusters * found.ClusterSize);
            ShowSide();
            using var history = new ScanHistory.BackgroundRun("Free-space search", volume.Root);
            FreeSpace free = null;
            try
            {
                free = await Task.Run(() => WorkPause.Run(pause, () => found.SearchFreeSpace(stop.Token, (done, of, files) =>
                {
                    // (told a few times a second, not for every megabyte read)
                    long now = sw.ElapsedMilliseconds;
                    if (now - Interlocked.Read(ref shown) < 250) return;
                    Interlocked.Exchange(ref shown, now);
                    double part = of > 0 ? done / (double)of : 0;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        string count = ToolList.Count(files, "file found", "files found");
                        activity.Report(title, of > 0 ? part : -1, done: count);
                        bar.Fill(part);
                        if (Work.Running) Work.Report(count, of > 0 ? part : -1, string.Format(Words.Get("{0} of {1} of the drive searched"), Format.Bytes(done * found.ClusterSize), Format.Bytes(of * found.ClusterSize)), Words.Get("Stop keeps everything found so far."));
                        _space?.Reached(part, files);
                    }));
                }, long.MaxValue, (cluster, bytes, type, pieces) =>
                {
                    // each file as it is found (a drive may hold a hundred thousand: not every one is drawn)
                    long now = sw.ElapsedMilliseconds;
                    if (now - Interlocked.Read(ref marked) < 30) return;
                    Interlocked.Exchange(ref marked, now);
                    double at = (cluster - firstCluster) / (double)clusters;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        bar.Mark(at);
                        latest.Text = pieces > 1 ? string.Format(Words.Get("Just found: a .{0} file of {1}, reassembled from {2} fragments"), type, Format.Bytes(bytes), pieces)
                                                 : string.Format(Words.Get("Just found: a .{0} of {1}"), type, Format.Bytes(bytes));
                        _space?.Found(at, type, bytes, pieces);
                    }));
                })));
            }
            catch (OperationCanceledException) { await history.FinishAsync("Stopped", "Free-space search stopped."); throw; }
            catch (Exception ex) { await history.FinishAsync("Failed", ex.Message); throw; }
            finally
            {
                _main.RemoveActivity(activity);
                Work.End();
                _space = null;
            }
            await history.FinishAsync(free.Stopped ? "Stopped" : "Completed", $"{free.Count:N0} files");
            if (_detached || found != source.Search) return;        // another drive was picked meanwhile
            source.Found(free);
            ForgetCopies();                                         // (a found file is known by its place among them)
            _searchTook = sw.Elapsed;
            Rebuild();
            _main.Toast((free.Count == 0 ? string.Format(Words.Get("No file was found whole in the free space of {0}"), volume.Root)
                                         : free.Count == 1 ? string.Format(Words.Get("1 file found in the free space of {0}"), volume.Root)
                                         : string.Format(Words.Get("{0} files found in the free space of {1}"), free.Count.ToString("N0"), volume.Root))
                        + (free.Stopped ? " " + Words.Get("(stopped before the end)") : ""));
        }

        /// <summary>The free space as it is read: a map of the drive with a white square where a file was found, and the last files found.</summary>
        sealed class SpaceSearch
        {
            const int Latest = 6, Line = 24;

            internal readonly FrameworkElement View;
            readonly SquareMap _map = new SquareMap { MinHeight = 84 };
            readonly TextBlock _unit, _count;
            readonly Grid _found = new Grid { Margin = V.Space(14, 0, 14, 0) };

            internal SpaceSearch(VolumeInfo volume, long bytes)
            {
                var title = V.Text(string.Format(Words.Get("Free space of {0}"), volume.Root), "PaneTitle");
                var free = V.Text(volume.FreeBytes > 0 ? Format.Bytes(volume.FreeBytes) : "");
                free.VerticalAlignment = VerticalAlignment.Center;
                free.Margin = V.Space(left: 8);
                var head = new Border { Style = V.StyleOf("PaneHead"), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { title, free } } };
                _unit = V.Text("", brush: V.Res("Text2"));
                _unit.Margin = V.Space(14, 0, 14, 8);
                _map.UnitChanged += () => _unit.Text = string.Format(Words.Get("One square is {0}"), Format.Bytes(_map.Unit));
                var key = new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = V.Space(right: 14, bottom: 8),
                    Children = { new System.Windows.Shapes.Rectangle { Width = 10, Height = 10, Fill = V.Res("Text"), Margin = V.Space(top: 1, right: 7) }, V.Text(Words.Alone(Words.Get("a file was found")), brush: V.Res("Text2")) },
                };
                _map.ShowSpace(bytes);
                _map.Margin = V.Space(14, 0, 14, 0);
                _count = V.Text(Words.Get("Just found"), "PaneTitle");
                foreach (var width in new[] { new GridLength(1.2, GridUnitType.Star), new GridLength(90), new GridLength(1.5, GridUnitType.Star) }) _found.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
                var added = V.Text(Words.Get("They are added to the list when the search ends. Their names and folders are lost."), brush: V.Res("Text2"));
                added.TextWrapping = TextWrapping.Wrap;
                added.Margin = V.Space(14, 8, 14, 10);
                var grid = new Grid();
                foreach (var height in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(Line * 6), GridLength.Auto }) grid.RowDefinitions.Add(new RowDefinition { Height = height });
                var lines = new Border { ClipToBounds = true, Child = _found };
                FrameworkElement[] parts = { head, new Grid { Children = { _unit, key } }, _map, new Border { Style = V.StyleOf("PaneHead"), Child = _count, Margin = V.Space(top: 6) }, lines, added };
                for (int i = 0; i < parts.Length; i++)
                {
                    Grid.SetRow(parts[i], i);
                    grid.Children.Add(parts[i]);
                }
                // where there is little room the list gives way to the map, down to its two newest lines
                grid.SizeChanged += (s, e) =>
                {
                    double rest = _map.MinHeight;
                    foreach (int row in new[] { 0, 1, 3, 5 }) rest += grid.RowDefinitions[row].ActualHeight;
                    grid.RowDefinitions[4].Height = new GridLength(Line * Math.Max(2, Math.Min(6, (int)((e.NewSize.Height - rest) / Line))));
                };
                View = grid;
            }

            internal void Reached(double share, int files)
            {
                _map.Read(share);
                _count.Text = Words.Get("Just found") + "  " + string.Format(Words.Get("{0}, newest first"), ToolList.Count(files, "file", "files"));
            }

            readonly List<(string Kind, string Size, string How)> _lines = new List<(string, string, string)>();

            internal void Found(double at, string type, long bytes, int pieces)
            {
                _map.Mark(at);
                _lines.Insert(0, (string.Format(Words.Get("{0} file"), type.ToUpperInvariant()), Format.Bytes(bytes),
                    Words.Alone(pieces > 1 ? string.Format(Words.Get("reassembled from {0} fragments"), pieces) : Words.Get("in one piece"))));
                if (_lines.Count > Latest) _lines.RemoveAt(Latest);
                _found.Children.Clear();
                _found.RowDefinitions.Clear();
                for (int i = 0; i < _lines.Count; i++)
                {
                    _found.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Line) });
                    string[] cells = { _lines[i].Kind, _lines[i].Size, _lines[i].How };
                    for (int c = 0; c < cells.Length; c++)
                    {
                        var text = V.Text(cells[c], brush: V.Res(c == 2 ? "Text2" : "Text"), weight: c == 1 ? FontWeights.SemiBold : (FontWeight?)null);
                        text.TextTrimming = TextTrimming.CharacterEllipsis;
                        text.VerticalAlignment = VerticalAlignment.Center;
                        if (c == 1) text.HorizontalAlignment = HorizontalAlignment.Right;
                        if (c == 2) text.Margin = V.Space(left: 18);
                        Grid.SetRow(text, i);
                        Grid.SetColumn(text, c);
                        _found.Children.Add(text);
                    }
                }
            }
        }
    }
}
