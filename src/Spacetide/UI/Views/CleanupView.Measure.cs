using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // How much there is to clean: every item measured beside the others, on the disk or in the open scan.
    internal partial class CleanupView
    {
        List<CleanupItem> _items;
        bool _measuring, _queued, _measurementStopped;
        DateTime _measuredAt = DateTime.MinValue;
        TimeSpan? _took;

#if TESTS
        /// <summary>These instead of the items of this PC: nothing of it is measured or cleaned by a check.</summary>
        internal async Task UseForTest(List<CleanupItem> items)
        {
            NothingRunningForScreenshots = false;
            while (_measuring) await Task.Delay(20);   // (the page measures its own items once it is shown, and these would be left out)
            _items = items;
            _rows.Clear();
            _ruled.Clear();
            _shared.Clear();
            _rows.AddRange(items.Select(item => new CleanRow(item)));
            Measure(force: true);
            while (_measuring) await Task.Delay(20);
        }

        internal IEnumerable<CleanRow> RowsForTest => Everything();
        internal long CleanableForTest => SumOf(Everything().Where(Counts).ToList());
        internal long MarkedForTest => SumOf(Everything().Where(row => row.Wanted && row.Marked != false).ToList(), marked: true);
        internal long HeadingForTest(string group) => _headings[group].Sum;
        internal CleanRow SectionForTest(string group) => _headings[group];
        internal void FilterForTest(string text) => _filter.Text = text;
#endif

        void Build()
        {
#if TESTS
            if (NothingRunningForScreenshots) _items = Cli.DemoTree.Cleanup(AppState.I.Tree);
            else
#endif
                _items = CleanupCatalog.Build();
            _rows.AddRange(_items.Select(item => new CleanRow(item)));
        }

        void MeasureAgain_Click(object sender, RoutedEventArgs e)
        {
            if (_measuring) return;   // (the button stops it then)
            Measure(force: true);
            FindBuilds(force: true);
        }

        /// <param name="listsOnly">Only what comes from cleaning lists: another one was turned on.</param>
        async void Measure(bool force, bool listsOnly = false)
        {
            _listsDue |= listsOnly && _measuring;   // (after the one that is going on)
            if (_measuring || _items == null || (_measurementStopped && !force)) return;
            _measurementStopped = false;
#if TESTS
            if (NothingRunningForScreenshots)
            {
                foreach (var row in _rows) row.Measured(row.Item.Id == "edge-cache");
                _took = TimeSpan.FromSeconds(1.4);
                _measuredAt = DateTime.Now;
                Refilter();
                return;
            }
#endif
            using var stop = new CancellationTokenSource();
            var pause = new WorkPause();
            var clock = new Stopwatch();
            var rows = listsOnly ? new List<CleanRow>() : _rows;
            int measured = 0, all = rows.Count + (ListsOn ? 1 : 0);
            using var turn = _main.ScheduleWork("clean", Words.Get("Measure cleanup items"), stop.Token, "clean");
            void Report() => _main.ShowToolActivity(this, "clean", string.Format(Words.Get("Measuring cleanup items ({0} of {1})"), measured.ToString("N0"), all.ToString("N0")), stop.Cancel,
                stop.IsCancellationRequested, pause: pause);
            using var stopping = stop.Token.Register(Report);
            using var button = new RunningButton(MeasureAgain, stop, Words.Get("Stop"));
            _measuring = true;
            _main.UpdateNavigation();
            _queued = turn.Waiting;
            foreach (var row in rows.Concat(_ruled)) row.Measure(keep: true);
            Lists.Say(null, measuring: true);
            Refilter();
            using var history = new ScanHistory.BackgroundRun("Measure cleanup items", "This PC");
            async Task MeasureItem(CleanRow row)
            {
                var tree = ScanFor(row);
                bool blocked = await Task.Run(() => WorkPause.Run(pause, () =>
                {
                    CleanupCatalog.Measure(row.Item, tree, stop.Token, Words.Get);
                    return row.Item.Blocked;
                }), stop.Token);
                measured++;
                row.Measured(blocked);
                Later();
                Report();
            }
            async Task MeasureLists()
            {
                bool listed = _ruled.Count > 0;
                await FindRules(pause, stop.Token);
                if (listed || _ruled.Count > 0) Refilter(still: true);
                if (all > rows.Count) { measured++; Report(); }
            }
            try
            {
                if (!await turn.Ready) throw new OperationCanceledException();
                using var loading = Loading.Begin(this, Words.Get("Measuring cleanup items"), report: false);
                _queued = false;
                clock.Start();
                Report();
                Later();
                await Task.WhenAll(rows.Select(MeasureItem).Append(MeasureLists()));
                if (!listsOnly)
                {
                    _measuredAt = DateTime.Now;
                    _took = pause.Without(clock.Elapsed);
                }
                LastFound.Note(LastFound.Cleanup, SafeNow().Sum(item => item.Bytes));
                await history.FinishAsync("Completed", $"{measured:N0} items");
            }
            catch (OperationCanceledException)
            {
                _measurementStopped = true;
                if (!listsOnly) _took = null;
                await history.FinishAsync("Stopped", $"{measured:N0} of {all:N0} items");
            }
            catch (Exception ex) { await history.FinishAsync("Failed", ex.Message); }
            finally
            {
                _main.ShowToolActivity(this, "clean", null);
                _measuring = _queued = false;
                MeasureAgain.IsEnabled = true;   // (Stop had switched it off)
                _main.UpdateNavigation();
                foreach (var row in Everything().Where(row => row.Measuring)) row.Measured(row.Blocked, stopped: true);
                Lists.Say(null, measuring: false);
                Refilter();
                if (Panes.SideShown) ShowChosen();
            }
            if (_listsDue && !_measurementStopped)
            {
                _listsDue = false;
                Measure(force: true, listsOnly: true);
                return;
            }
            // what was turned on is shown: its rows can be far down in a list that was there before
            if (_turnedOn != null && !_measurementStopped && Panes.SideShown && _filter.Text.Length == 0) ShowGroup(_turnedOn);
            _turnedOn = null;
            _listsDue = false;
        }

        /// <summary>The scan, for the items whose size is in it.  The others do without: a Recycle Bin on a drive that does not answer
        /// for minutes kept the whole scan in memory, with the window long closed to the tray.</summary>
        static FileTree ScanFor(CleanRow row) => row.Item.TreeMeasure == null ? null : AppState.I.Tree;

        /// <summary>What is left of these after a clean-up.</summary>
        async Task Remeasure(IEnumerable<CleanRow> some)
        {
            using var loading = Loading.Begin(this, Words.Get("Measuring remaining files"));
            some = WithShared(some);
            await Task.WhenAll(some.Where(row => row.Rule == null).Select(async row =>
            {
                var tree = ScanFor(row);
                row.Picked = null;   // (what was picked inside is what went)
                row.Measure(keep: false);
                bool blocked = await Task.Run(() =>
                {
                    CleanupCatalog.Measure(row.Item, tree, CancellationToken.None, Words.Get);
                    return row.Item.Blocked;
                });
                row.Measured(blocked);
            }).Append(RemeasureRules(some.Where(row => row.Rule != null).ToList())));
            Refilter();
            if (Panes.SideShown) ShowChosen();
        }
    }
}
