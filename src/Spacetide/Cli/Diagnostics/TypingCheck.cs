using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // Whether typing stutters: words typed and deleted a key at a time in the boxes that filter long lists.
    public partial class MainWindow
    {
        /// <summary>Every piece of work of the window's thread: when it began, how long it held the window, and what it was.</summary>
        sealed class Holds : IDisposable
        {
            static readonly PropertyInfo Name = typeof(DispatcherOperation).GetProperty("Name", BindingFlags.Instance | BindingFlags.NonPublic);
            readonly DispatcherHooks _hooks;
            readonly Stopwatch _clock;
            int _deep;
            double _from;
            internal readonly List<(double From, double Ms, string What)> Pieces = new List<(double, double, string)>();

            internal Holds(Dispatcher window, Stopwatch clock)
            {
                (_hooks, _clock) = (window.Hooks, clock);
                _hooks.OperationStarted += Started;
                _hooks.OperationCompleted += Ended;
                _hooks.OperationAborted += Aborted;
            }

            void Started(object sender, DispatcherHookEventArgs e)
            {
                if (_deep++ == 0) _from = _clock.Elapsed.TotalMilliseconds;
            }

            void Ended(object sender, DispatcherHookEventArgs e)
            {
                if (_deep == 0 || --_deep > 0) return;
                double ms = _clock.Elapsed.TotalMilliseconds - _from;
                if (ms >= 0.5) Pieces.Add((_from, ms, e.Operation.Priority + " " + Name?.GetValue(e.Operation)));
            }

            // (one that is taken back never ran)
            void Aborted(object sender, DispatcherHookEventArgs e) { }

            public void Dispose()
            {
                _hooks.OperationStarted -= Started;
                _hooks.OperationCompleted -= Ended;
                _hooks.OperationAborted -= Aborted;
            }
        }

        /// <summary>--reopen-test with --typing-times "explore,files": the saved scan opened, then words typed and deleted a key
        /// at a time, 120 and 60 ms apart, in the boxes of the pages named.</summary>
        async Task<(string Report, bool Passed)> TypingTimes(string pages)
        {
            var lines = new List<string> { $"rendering tier {System.Windows.Media.RenderCapability.Tier >> 16}, window {ActualWidth:N0}x{ActualHeight:N0}, {AppState.I.Tree?.Count:N0} entries; longest pause: one piece of work of the window's thread" };
            bool passed = true;
            foreach (string page in pages.Split(','))
            {
                string[] asked = page.Split(new[] { '=' }, 2);   // (explore=test: these words alone, including any further '=')
                try { await Page(asked[0], asked.Length == 2 ? asked[1] : null); }
                catch (Exception ex) { passed = false; lines.Add(page + " FAILED: " + ex); }
            }
            return (string.Join(Environment.NewLine, lines), passed);

            async Task Page(string page, string only)
            {
                if (only == "") throw new ArgumentException("A typing test needs at least one character.");
                string[] files = only != null ? new[] { only } : new[] { "test", "e", "*.txt", "size:>1mb", "zebra7q" };
                switch (page)
                {
                    case "explore":
                    case "explore2":
                    case "explore3":
                        var explore = GetView<ExploreView>("explore");
                        ShowView("explore");
                        if (page != "explore") explore.AddChartPanel(page == "explore2" ? ChartKind.Sunburst : ChartKind.Bars);
                        await Calm();
                        foreach (string words in files) await Type(page, explore.Find, words, () => explore.Results.ShowsResultsFor(words));
                        break;
                    case "files":
                        var largest = GetView<LargestFilesView>("files");
                        ShowView("files");
                        await Calm();
                        foreach (string words in files) await Type(page, largest.Search, words, () => largest.ShowsResultsFor(words));
                        break;
                    case "types":
                        var types = GetView<FileTypesView>("types");
                        ShowView("types");
                        await Calm();
                        lines.Add($"types without a filter: counted in {CountTypes():N1} ms");
                        foreach (string words in files) await Type(page, types.Search, words, () => types.ShowsResultsFor(words));
                        break;
                    default:
                        if (await LongList(page) is not var (box, there, list)) throw new ArgumentException("No box is known for " + page);
                        await Calm();
                        foreach (string words in files)
                        {
                            there(words);   // (how many there must be is counted before anything is timed)
                            await Type(page, box, words, () => there(words), list);
                        }
                        break;
                }
            }

            async Task Type(string page, SearchBox box, string words, Func<bool> shown, System.Windows.Controls.ItemsControl list = null)
            {
                foreach (int gap in new[] { 120, 60 })
                    lines.AddRange(await TypeWords(page, box, words, gap, shown, list));
            }

            async Task Calm()
            {
                for (int calm = 0; calm < 25; calm++)
                {
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    if (HasActiveWork) calm = -1;
                    await Task.Delay(10);
                }
            }
        }

        /// <summary>The best of nine: all files of the scan by their types.</summary>
        static double CountTypes() => Enumerable.Range(0, 9).Min(_ =>
        {
            var clock = Stopwatch.StartNew();
            FileTypesView.Aggregate(AppState.I.Tree, AppState.I.Tree.Root, new long[16]);
            return clock.Elapsed.TotalMilliseconds;
        });

        // Setting Text raises no PreviewKeyDown. A real key also puts off the work done when the window is at rest.
        void TypeKey(SearchBox box, string text)
        {
            RestLater();
            box.Text = text;
            box.CaretIndex = text.Length;
        }

        /// <summary>The words typed and deleted again, three times. Each key is handed to the window from another thread at its
        /// moment: how long it waits is how late its letter shows. A pause is one piece of work of the window's thread.</summary>
        async Task<List<string>> TypeWords(string page, SearchBox box, string words, int gap, Func<bool> shown, System.Windows.Controls.ItemsControl list)
        {
            const int Rounds = 3;
            var texts = Enumerable.Range(1, words.Length).Select(n => words.Substring(0, n)).Concat(Enumerable.Range(0, words.Length).Reverse().Select(n => words.Substring(0, n))).ToArray();
            var clock = Stopwatch.StartNew();
            var pauses = new List<double>();
            var sums = new List<double>();
            var waits = new List<double>();
            var answers = new List<double>();
            var worst = new List<(double From, double Ms, string What)>();
            int gen0 = GC.CollectionCount(0), gen1 = GC.CollectionCount(1), gen2 = GC.CollectionCount(2);
            box.Focus();
            int all = list?.Items.Count ?? 0, found = 0;
            var heights = new SortedSet<double>();
            for (int round = 0; round < Rounds; round++)
            {
                for (int part = 0; part < 2; part++)
                {
                    var keys = texts.Skip(part * words.Length).Take(words.Length).ToArray();
                    await Task.Delay(500);
                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    using var holds = new Holds(Dispatcher, clock);
                    var posted = new double[keys.Length];
                    var handled = new double[keys.Length];
                    var last = new TaskCompletionSource<bool>();
                    double begin = clock.Elapsed.TotalMilliseconds + 20;
                    _ = Task.Run(() =>
                    {
                        for (int i = 0; i < keys.Length; i++)
                        {
                            int key = i;
                            while (clock.Elapsed.TotalMilliseconds < begin + key * gap) Thread.SpinWait(20);
                            posted[key] = clock.Elapsed.TotalMilliseconds;
                            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                            {
                                handled[key] = clock.Elapsed.TotalMilliseconds;
                                TypeKey(box, keys[key]);
                                if (key == keys.Length - 1) last.SetResult(true);
                            }));
                        }
                    });
                    await last.Task;
                    if (part == 0)
                    {
                        while (!shown())
                        {
                            if (clock.Elapsed.TotalMilliseconds - posted[keys.Length - 1] >= 30000)
                                throw new TimeoutException("The expected results did not appear for " + words);
                            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        }
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);   // laid out
                        found = list?.Items.Count ?? 0;
                        // (rows of two heights: WPF goes through all of a list at each layout)
                        for (int i = 0; i < Math.Min(found, 12); i++)
                            if (list.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement row) heights.Add(row.ActualHeight);
                        answers.Add(clock.Elapsed.TotalMilliseconds - posted[keys.Length - 1]);
                    }
                    for (int calm = 0; calm < 20; calm++)   // (what follows the last key belongs to it)
                    {
                        await Task.Delay(20);
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        if (HasActiveWork) calm = -1;
                    }
                    for (int i = 0; i < keys.Length; i++)
                    {
                        double from = posted[i], to = i + 1 < keys.Length ? posted[i + 1] : double.MaxValue;
                        var mine = holds.Pieces.Where(p => p.From >= from && p.From < to).ToList();
                        pauses.Add(mine.Count == 0 ? 0 : mine.Max(p => p.Ms));
                        sums.Add(mine.Sum(p => p.Ms));
                        waits.Add(handled[i] - posted[i]);
                    }
                    worst.AddRange(holds.Pieces);
                }
            }
            double Middle(List<double> all) => all.OrderBy(x => x).ElementAt(all.Count / 2);
            var said = new List<string>
            {
                $"{page,-10} {"\"" + words + "\"",-14} {gap,4} ms: longest pause {pauses.Max(),6:N1}, middle {Middle(pauses),6:N1}; window busy per key {sums.Max(),6:N1}, middle {Middle(sums),6:N1}; " +
                $"longest wait of a key {waits.Max(),6:N1}; answer {Middle(answers),6:N1} ms after the last key; collections {GC.CollectionCount(0) - gen0}/{GC.CollectionCount(1) - gen1}/{GC.CollectionCount(2) - gen2}" + (list == null ? "" : $"; {found:N0} of {all:N0} rows, {string.Join(" and ", heights)} high"),
            };
            // (the first letter brings the results in the place of the folders, and the last one deleted the folders back)
            said.Add("             longest (usual) pause per key: " + string.Join(", ", texts.Select((text, key) =>
            {
                var mine = pauses.Where((p, i) => i % texts.Length == key).ToList();
                return $"{(text.Length == 0 ? "(empty)" : text)} {mine.Max():N0} ({Middle(mine):N0})";
            })));
            foreach (var kind in worst.Where(p => p.Ms > 10).GroupBy(p => p.What).OrderByDescending(g => g.Max(p => p.Ms)).Take(4))
                said.Add($"             {kind.Max(p => p.Ms),6:N1} ms, {kind.Count()} over 10 ms: {kind.Key}");
            return said;
        }
    }
}
