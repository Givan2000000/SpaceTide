#if TESTS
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
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--reopen-test with --first-steps &lt;folder&gt;: what a person does first after a start, each step once and once more:
        /// a search, a menu, charts, the picker, files for Rename, a scan of the folder.  The first time holds what is still to be compiled.</summary>
        async Task<string> FirstSteps(string folder)
        {
            var lines = new List<string> { $"{"step",-26} {"first",8} {"again",8}   ms until drawn and idle" };
            async Task Idle() => await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            async Task Step(string name, Func<Task> act, Func<Task> back = null)
            {
                double Took(System.Diagnostics.Stopwatch clock) => clock.Elapsed.TotalMilliseconds;
                var took = new double[2];
                for (int i = 0; i < 2; i++)
                {
                    await Idle();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    await act();
                    await Idle();
                    took[i] = Took(clock);
                    if (back != null) await back();
                    await Task.Delay(150);
                }
                lines.Add($"{name,-26} {took[0],8:N1} {took[1],8:N1}");
            }
            Func<Task> Do(Action act) => () => { act(); return Task.CompletedTask; };
            async Task Close(Func<Window> open)
            {
                for (int i = 0; i < 400 && open() == null; i++) await Task.Delay(5);
                await Idle();
                open()?.Close();
            }

            ShowView("explore");
            await Task.Delay(2500);
            var explore = GetView<ExploreView>("explore");
            var tree = AppState.I.Tree;
            await Step("search", Do(() => SearchFor("dll")), Do(() => SearchFor("")));
            await Step("search with filters", Do(() => SearchFor("ext:dll size:>1mb")), Do(() => SearchFor("")));
            await Step("menu of an item", Do(() =>
            {
                var menu = ItemMenu.For(this, tree, new[] { tree.ChildList[tree.ChildStart[tree.Root]] });
                menu.Measure(new Size(2000, 2000));
            }));
            var kind = Settings.Current.Chart;
            foreach (var chart in new[] { ChartKind.Sunburst, ChartKind.Bars, ChartKind.Icicle, ChartKind.Treemap }.OrderBy(c => c == kind))
                await Step("chart " + chart, Do(() => { explore.ShowChart(chart); UpdateLayout(); }), Do(() => explore.ShowChart(kind)));
            await Step("all keys and commands", async () =>
            {
                var closing = Dispatcher.InvokeAsync(() => Close(() => OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible)), DispatcherPriority.ApplicationIdle).Task.Unwrap();
                KeysDialog.Show(this);
                await closing;
            });
            await Step("Add files or folders", async () =>
            {
                var add = ScanSetDialog.AddItems(this, null, null, deleting: false);
                var closing = Dispatcher.InvokeAsync(() => Close(() => OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible)), DispatcherPriority.ApplicationIdle).Task.Unwrap();
                add.Show();
                await closing;
            });
            var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Take(300).ToArray();
            ShowView("rename");
            await Task.Delay(1500);
            var rename = GetView<RenameView>("rename");
            await Step("300 files for Rename", async () =>
            {
                rename.AddPaths(files);
                for (int i = 0; i < 1000 && HasActiveWork; i++) await Task.Delay(5);
            });
            await Step("a scan of a folder", () => StartScanAsync(folder, forceFull: true));
            return string.Join(Environment.NewLine, lines);
        }

        /// <summary>--reopen-test with --several-tasks &lt;own folder&gt; --scan-also "C:\\One|D:\\Two": three scans, a copy, a duplicate search and
        /// a list for Rename, one after another and then all at once, while words are typed in the search box.  How long each
        /// took, how long a key waited, and what it cost.  --parts: m that, f 50 copies of small files, t 12 of large ones, h what 50 that go on cost the
        /// window (all of them without it); --rounds.  With --stalls, --profile "50 copies at once" names all the window does then.  Its files are made once in the folder given; the copies are deleted.</summary>
        async Task<string> SeveralTasks(string folder, string[] scans)
        {
            var lines = new List<string>();
            var me = System.Diagnostics.Process.GetCurrentProcess();
            string source = Path.Combine(folder, "to copy"), twice = Path.Combine(folder, "twice"), names = Path.Combine(folder, "names"), target = Path.Combine(folder, "copies");
            await Task.Run(() => MakeTaskFiles(source, twice, names));
            if (Directory.Exists(target)) Directory.Delete(target, true);

            async Task Scan(string path)
            {
                path = ScanSet.Canonical(path);
                var run = new RunningScan(Settings.Current.ScanOptionsFor(path, ScanMethod.Enumerate), CreateLiveScan(path));
                await (run.Behind = ScanBehind(run, "home"));
                if (!AppState.I.Trees.Remove(path)) throw new InvalidOperationException("No scan of " + path);
            }
            int copies = 0;
            async Task<CopyView> Ready(params string[] what)
            {
                var page = new CopyView(this);
                page.To.Text = Path.Combine(target, (++copies).ToString());
                await page.AddPaths(what);
                for (int i = 0; i < 400 && !page.Go.IsEnabled; i++) await Task.Delay(5);
                return page;
            }
            async Task Run(CopyView page)
            {
                page.Go.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                while (page.Transferring) await Task.Delay(5);
            }
            int Files(string of) => Directory.EnumerateFiles(of, "*", SearchOption.AllDirectories).Count();
            async Task Copy()
            {
                var page = await Ready(Directory.GetFileSystemEntries(source));
                await Run(page);
                if (Files(page.To.Text) != Files(source)) throw new InvalidOperationException($"{Files(page.To.Text)} files were copied");
            }
            async Task Same()
            {
                var page = GetView<DuplicatesView>("dupes");
                page.SetLocations(twice);
                await page.RunSearchForTest();
            }
            async Task Rename()
            {
                var page = GetView<RenameView>("rename");
                page.AddPaths(new[] { names });
                do await Task.Delay(20); while (_slots.Any(s => s.Page == "rename") || Loading.GetPending(NavRename) > 0);
            }
            var jobs = new List<(string Name, Func<Task> Run)>();
            foreach (string path in scans) jobs.Add(("scan of " + Path.GetFileName(path), () => Scan(path)));
            jobs.Add(("copy", Copy));
            jobs.Add(("duplicates", Same));
            jobs.Add(("list for Rename", Rename));

            GetView("copy");   // (what another transfer ends beside)
            ShowView("explore");
            await Task.Delay(1500);
            async Task Measure(string what, Func<Task> run, bool type)
            {
                if (_stalls != null) (_stalls.Doing, _stalls.Always) = (what, Arg("--profile") is string wanted && what.StartsWith(wanted));
                GC.Collect();
                me.Refresh();
                var before = me.TotalProcessorTime;
                TimeSpan Window() => me.Threads.Cast<System.Diagnostics.ProcessThread>().First(t => t.Id == GetCurrentThreadId()).TotalProcessorTime;
                var own = Window();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double last = 0, longest = 0, key = 0;
                int over = 0, threads = 0;
                long memory = 0;
                var beat = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(5) };
                beat.Tick += (s, e) =>
                {
                    double now = clock.Elapsed.TotalMilliseconds, gap = now - last;
                    last = now;
                    if (gap > 50) over++;
                    longest = Math.Max(longest, gap);
                };
                beat.Start();
                bool done = false;
                var waits = new List<double>();
                var box = GetView<ExploreView>("explore").Find;
                var typing = type ? Task.Run(async () =>
                {
                    const string Words = "windows system";
                    for (int i = 0; !Volatile.Read(ref done); i++)
                    {
                        string text = Words.Substring(0, i % Words.Length + 1);
                        double posted = clock.Elapsed.TotalMilliseconds;
                        await Dispatcher.InvokeAsync(() => { waits.Add(clock.Elapsed.TotalMilliseconds - posted); box.Text = text; }, DispatcherPriority.Input);
                        await Task.Delay(120);
                    }
                }) : Task.CompletedTask;
                var watching = Task.Run(async () =>
                {
                    while (!Volatile.Read(ref done))
                    {
                        me.Refresh();
                        threads = Math.Max(threads, me.Threads.Count);
                        memory = Math.Max(memory, me.PrivateMemorySize64);
                        await Task.Delay(50);
                    }
                });
                await run();
                double took = clock.Elapsed.TotalMilliseconds;
                Volatile.Write(ref done, true);
                if (_stalls != null) _stalls.Always = false;
                await typing;
                await watching;
                beat.Stop();
                me.Refresh();
                own = Window() - own;
                waits.Sort();
                if (waits.Count > 0) key = waits[waits.Count - 1];
                lines.Add($"{what,-28} {took,8:N0} ms, processor {(me.TotalProcessorTime - before).TotalMilliseconds,8:N0} ms (the window's {own.TotalMilliseconds,5:N0}), longest pause {longest,5:N0} ms, over 50 ms {over,3}, threads {threads,4}, private {memory / 1048576,5:N0} MB" +
                          (type ? $", a key waited {waits[waits.Count / 2]:N1} ms (median), {waits[(int)(waits.Count * 0.95)]:N0} (95 %), {key:N0} (longest of {waits.Count})" : ""));
            }
            int atOnce = _atOnce;
            async Task<CopyView[]> Many(int count, Func<int, string> what)
            {
                var made = new CopyView[count];
                for (int i = 0; i < count; i++) made[i] = await Ready(what(i));
                return made;
            }
            string Short(int i) => Path.Combine(source, "folder " + i % 40);
            string Large(int i) => Path.Combine(source, "large", "film " + i % 6 + ".bin");
            void Open(bool tasks) { if (_tasksOpen != tasks) ActivityButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }

            // what a person has going on
            async Task Mixed()
            {
                foreach (var job in jobs) await Measure(job.Name, job.Run, type: false);
                await Measure("one after another, typing", async () => { foreach (var job in jobs) await job.Run(); }, type: true);
                await Measure("all at once, typing", async () =>
                {
                    var ended = new List<string>();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    await Task.WhenAll(jobs.Select(async job =>
                    {
                        await job.Run();
                        ended.Add($"{job.Name} {clock.ElapsedMilliseconds:N0}");
                    }));
                    lines.Add("    " + string.Join(", ", ended));
                }, type: true);
                await Measure("two copies, one by one", async () => { await Copy(); await Copy(); }, type: false);
                await Measure("two copies at once", () => Task.WhenAll(Copy(), Copy()), type: false);
                await Measure("a scan, then a copy", async () => { await Scan(scans[scans.Length - 1]); await Copy(); }, type: false);
                await Measure("a scan beside a copy", () => Task.WhenAll(Scan(scans[scans.Length - 1]), Copy()), type: false);
            }
            // many copies of small files
            async Task Fifty()
            {
                var pages = await Many(50, Short);
                await Measure("50 copies, each after another", async () => { foreach (var page in pages) await Run(page); }, type: false);
                foreach (bool queue in new[] { true, false })
                {
                    pages = await Many(50, Short);
                    SetWorkMode(queue ? 1 : 0);
                    await Measure("50 copies " + (queue ? "in the queue" : "at once"), () => Task.WhenAll(pages.Select(Run)), type: true);
                }
            }
            // copies of one large file each
            async Task Twelve()
            {
                foreach (bool queue in new[] { true, false })
                {
                    var pages = await Many(12, Large);
                    SetWorkMode(queue ? 1 : 0);
                    await Measure("12 large copies " + (queue ? "in the queue" : "at once"), () => Task.WhenAll(pages.Select(Run)), type: true);
                }
            }
            // what the window has to do for copies that go on for long
            async Task Held()
            {
                SetWorkMode(0);
                BusyCard[] Cards() => _cards.Where(card => card.Transfer != null && card.Pause != null).ToArray();
                var pages = await Many(50, Large);
                var all = Task.WhenAll(pages.Select(Run));
                for (int i = 0; i < 3000 && Cards().Count(card => card.Pause.Paused) < pages.Length; i++)
                {
                    foreach (var card in Cards()) card.Pause.Set(true);
                    await Dispatcher.Yield(DispatcherPriority.Normal);
                }
                await Task.Delay(1000);
                foreach (bool open in new[] { false, true })
                {
                    Open(open);
                    await Task.Delay(500);
                    await Measure($"{Cards().Length} copies held, 3 s{(open ? ", tasks open" : "")}", () => Task.Delay(3000), type: true);
                }
                Open(false);
                foreach (var card in Cards()) { card.Pause.Set(false); card.Stop(); }
                await all;
            }
            string parts = Arg("--parts") ?? "mfth";
            for (int round = 1; round <= (int.TryParse(Arg("--rounds"), out int n) ? n : 2); round++)
            {
                foreach (char part in parts)
                {
                    await (part == 'm' ? Mixed() : part == 'f' ? Fifty() : part == 't' ? Twelve() : Held());
                    SetWorkMode(atOnce);
                    if (Directory.Exists(target)) await Task.Run(() => Directory.Delete(target, true));
                }
                GetView<RenameView>("rename").ClearBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await Task.Delay(4000);
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                me.Refresh();
                lines.Add($"left behind: {GC.GetTotalMemory(true) / 1048576.0:N1} MB managed, {me.PrivateMemorySize64 / 1048576:N0} MB private, {NativeArena.LiveCount} arenas ({NativeArena.LiveBytes / 1048576.0:N1} MB), " +
                          $"{_cards.Count} cards, {_slots.Count} slots, {_transfers.Count} transfers, {me.HandleCount} handles, {me.Threads.Count} threads");
                lines.Add("");
            }
            GetView<ExploreView>("explore").Find.Text = "";
            return string.Join(Environment.NewLine, lines);
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern int GetCurrentThreadId();

        static void MakeTaskFiles(string source, string twice, string names, bool copies = true)
        {
            var random = new Random(7);
            void Fill(string path, long bytes, int seed)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var block = new byte[1 << 20];
                new Random(seed).NextBytes(block);
                using var file = File.Create(path);
                for (long at = 0; at < bytes; at += block.Length)
                {
                    BitConverter.GetBytes(at + 1).CopyTo(block, 0);
                    file.Write(block, 0, (int)Math.Min(block.Length, bytes - at));
                }
            }
            if (copies && !Directory.Exists(source))
            {
                for (int i = 0; i < 3000; i++) Fill(Path.Combine(source, "folder " + i % 40, $"file {i}.dat"), random.Next(200, 60_000), i);
                for (int i = 0; i < 6; i++) Fill(Path.Combine(source, "large", $"film {i}.bin"), 300L << 20, i);
            }
            if (!Directory.Exists(twice))
                for (int i = 0; i < 4000; i++) Fill(Path.Combine(twice, "folder " + i % 50, $"file {i}.dat"), 110_000 + i / 2 * 16, i / 2);
            if (!Directory.Exists(names))
                for (int d = 0; d < 100; d++)
                {
                    string folder = Directory.CreateDirectory(Path.Combine(names, "folder " + d)).FullName;
                    for (int i = 0; i < 300; i++) File.Create(Path.Combine(folder, $"IMG_{d:00}{i:0000}.jpg")).Dispose();
                }
        }
    }
}
#endif
