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
            _items = items;
            _rows.Clear();
            _rows.AddRange(items.Select(item => new CleanRow(item)));
            Measure(force: true);
            while (_measuring) await Task.Delay(20);
        }

        internal IEnumerable<CleanRow> RowsForTest => Everything();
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

        async void Measure(bool force)
        {
            if (_measuring || _items == null || (_measurementStopped && !force)) return;
            _measurementStopped = false;
#if TESTS
            if (NothingRunningForScreenshots)
            {
                foreach (var row in _rows) Measured(row, row.Item.Id == "edge-cache");
                _took = TimeSpan.FromSeconds(1.4);
                _measuredAt = DateTime.Now;
                Refilter();
                return;
            }
#endif
            using var stop = new CancellationTokenSource();
            var pause = new WorkPause();
            var clock = new Stopwatch();
            int measured = 0;
            using var turn = _main.ScheduleWork("clean", Words.Get("Measure cleanup items"), stop.Token, "clean");
            void Report() => _main.ShowToolActivity(this, "clean", string.Format(Words.Get("Measuring cleanup items ({0} of {1})"), measured.ToString("N0"), _rows.Count.ToString("N0")), stop.Cancel,
                stop.IsCancellationRequested, pause: pause);
            using var stopping = stop.Token.Register(Report);
            using var button = new RunningButton(MeasureAgain, stop, Words.Get("Stop"));
            _measuring = true;
            _main.UpdateNavigation();
            _queued = turn.Waiting;
            foreach (var row in _rows)
            {
                row.Measuring = true;
                row.Changed();
            }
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
                Measured(row, blocked);
                Later();
                Report();
            }
            try
            {
                if (!await turn.Ready) throw new OperationCanceledException();
                using var loading = Loading.Begin(this, Words.Get("Measuring cleanup items"), report: false);
                _queued = false;
                clock.Start();
                Report();
                Later();
                await Task.WhenAll(_rows.Select(MeasureItem));
                _measuredAt = DateTime.Now;
                _took = pause.Without(clock.Elapsed);
                LastFound.Note(LastFound.Cleanup, SafeNow().Sum(item => item.Bytes));
                await history.FinishAsync("Completed", $"{measured:N0} items");
            }
            catch (OperationCanceledException)
            {
                _measurementStopped = true;
                _took = null;
                await history.FinishAsync("Stopped", $"{measured:N0} of {_rows.Count:N0} items");
            }
            catch (Exception ex) { await history.FinishAsync("Failed", ex.Message); }
            finally
            {
                _main.ShowToolActivity(this, "clean", null);
                _measuring = _queued = false;
                MeasureAgain.IsEnabled = true;   // (Stop had switched it off)
                _main.UpdateNavigation();
                foreach (var row in _rows.Where(row => row.Measuring)) Measured(row, row.Blocked);
                Refilter();
                if (Panes.SideShown) ShowChosen();
            }
        }

        /// <summary>The scan, for the items whose size is in it.  The others do without: a Recycle Bin on a drive that does not answer
        /// for minutes kept the whole scan in memory, with the window long closed to the tray.</summary>
        static FileTree ScanFor(CleanRow row) => row.Item.TreeMeasure == null ? null : AppState.I.Tree;

        static void Measured(CleanRow row, bool blocked)
        {
            row.Measuring = false;
            row.Blocked = blocked;
            row.Changed();
        }

        /// <summary>What is left of these after a clean-up.</summary>
        async Task Remeasure(IEnumerable<CleanRow> some)
        {
            using var loading = Loading.Begin(this, Words.Get("Measuring remaining files"));
            await Task.WhenAll(some.Select(async row =>
            {
                var tree = ScanFor(row);
                row.Picked = null;   // (what was picked inside is what went)
                row.Measuring = true;
                row.Changed();
                bool blocked = await Task.Run(() =>
                {
                    CleanupCatalog.Measure(row.Item, tree, CancellationToken.None, Words.Get);
                    return row.Item.Blocked;
                });
                Measured(row, blocked);
            }));
            Refilter();
            if (Panes.SideShown) ShowChosen();
        }
    }
}
