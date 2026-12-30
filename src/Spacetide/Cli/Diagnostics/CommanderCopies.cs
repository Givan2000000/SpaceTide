using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.UI;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// <c>--render x.png --view commander --action commander-copies</c>: many files and several copies at once in Commander, with their
    /// folders open in panels: whether all of it arrives, whether the lists show it, and how long the window takes to answer
    /// meanwhile.  The files are made in the temporary folder.  Writes <c>x.png.copies.txt</c>, ending COPIES PASSED or COPIES FAILED.
    /// </summary>
    internal static class CommanderCopies
    {
        /// <summary>How long the window takes to answer, asked every few milliseconds, as a key press would be.</summary>
        sealed class Answers : IDisposable
        {
            readonly List<double> _took = new List<double>();
            readonly Thread _asks;
            volatile bool _done;

            internal Answers(Dispatcher window)
            {
                _asks = new Thread(() =>
                {
                    while (!_done)
                    {
                        var clock = Stopwatch.StartNew();
                        window.Invoke(() => { }, DispatcherPriority.Input);
                        _took.Add(clock.Elapsed.TotalMilliseconds);
                        Thread.Sleep(5);
                    }
                }) { IsBackground = true };
                _asks.Start();
            }

            internal string Said;

            public void Dispose()
            {
                _done = true;
                _asks.Join(2000);
                var took = _took.ToArray();
                Array.Sort(took);
                Said = took.Length == 0 ? "" : $"answers: middle {took[took.Length / 2]:F1}, 99 of 100 within {took[(int)(took.Length * .99)]:F0}, longest {took[took.Length - 1]:F0} ms ({took.Count(t => t > 50)} of {took.Length} over 50)";
            }
        }

        static void Make(string folder, int files, int least, int most, int perFolder)
        {
            Directory.CreateDirectory(folder);
            var chance = new Random(files);
            var sizes = Enumerable.Range(0, files).Select(i => chance.Next(least, most)).ToArray();
            for (int i = 0; perFolder > 0 && i * perFolder < files; i++) Directory.CreateDirectory(Path.Combine(folder, "folder " + i));
            Parallel.For(0, files, i =>
            {
                var bytes = new byte[sizes[i]];
                new Random(i).NextBytes(bytes);
                File.WriteAllBytes(Path.Combine(perFolder > 0 ? Path.Combine(folder, "folder " + i / perFolder) : folder, $"file {i}.dat"), bytes);
            });
        }

        /// <summary>What of the one folder is missing or different in the other.</summary>
        static string Differs(string from, string to)
        {
            string[] Under(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(path => path.Substring(folder.Length)).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            string[] wanted = Under(from), there = Under(to);
            if (!wanted.SequenceEqual(there)) return $"{wanted.Length} files wanted, {there.Length} there";
            int wrong = 0;
            Parallel.ForEach(wanted, new ParallelOptions { MaxDegreeOfParallelism = 8 }, name =>
            {
                using var a = new FileStream(from + name, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
                using var b = new FileStream(to + name, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
                byte[] one = new byte[1 << 20], other = new byte[1 << 20];
                bool same = a.Length == b.Length;
                while (same)
                {
                    int read = a.Read(one, 0, one.Length);
                    if (read == 0) break;
                    for (int at = 0; at < read;) at += Math.Max(1, b.Read(other, at, read - at));
                    for (int i = 0; same && i < read; i++) same = one[i] == other[i];
                }
                if (!same) Interlocked.Increment(ref wrong);
            });
            return wrong == 0 ? null : wrong + " files differ";
        }

        internal static async Task<bool> Run(MainWindow main, string output)
        {
            bool all = true;
            string report = output + ".copies.txt", root = Path.Combine(Path.GetTempPath(), "spacetide-copies-" + Guid.NewGuid().ToString("N"));
            File.Delete(report);
            void Say(string line) => File.AppendAllText(report, line + Environment.NewLine);
            void Check(bool ok, string what) { all &= ok; Say((ok ? "PASS " : "FAIL ") + what); }
            async Task<bool> Until(Func<bool> done, int within)
            {
                for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < within; await Task.Delay(10)) if (done()) return true;
                return done();
            }
            // Files inside AppData stay where they are (Safety), so with the usual TEMP the move below would only be refused.
            if (Safety.CannotOrganize(Path.Combine(root, "file")) is string kept)
            {
                Check(false, $"the test files need a folder outside AppData: set TEMP to one ({root} is {kept})");
                Say("COPIES FAILED");
                return false;
            }
            TransferHere.Answer = item => ConflictChoice.Skip;
            try
            {
                string[] names = { "flat", "deep", "mixed", "large" };
                string From(string name) => Path.Combine(root, "from", name);
                string To(string name, string round) => Path.Combine(root, round, name);
                Make(From("flat"), 20000, 1000, 16000, 0);
                bool only = Environment.GetCommandLineArgs().Contains("--moves");
                if (only)
                {
                    Make(To("flat", "first"), 20000, 1000, 16000, 0);
                    names = new[] { "flat" };
                }
                else
                {
                    Make(From("deep"), 20000, 1000, 16000, 100);
                    Make(From("mixed"), 2000, 100000, 2000000, 50);
                    Make(From("large"), 3, 700 << 20, 701 << 20, 0);
                }
                AppState.I.SetTree(null);
                Settings.Current.KeepMoveUndo = true;
                Settings.Current.PasteVerify = Settings.Current.PasteInWindow = false;
                main.ShowView("commander");
                var page = main.GetView<CommanderView>("commander");
                page.Lay("h1(1,1,1,1)");
                await page.Settled();
                var panels = page.PanelsForTest;

                // The panel shows the folder the files go into, as with a copy between two panels.
                async Task<double> Copies(string round, bool together)
                {
                    foreach (string name in names) Directory.CreateDirectory(To(name, round));
                    for (int i = 0; i < names.Length; i++) panels[i].Open(To(names[i], round));
                    await page.Settled();
                    await Task.Delay(3000);     // (what was written before is on the drive)
                    var answers = new Answers(main.Dispatcher);
                    var clock = Stopwatch.StartNew();
                    var took = new double[names.Length];
                    async Task One(int i)
                    {
                        var own = Stopwatch.StartNew();
                        await PasteHere.Give(main, Directory.GetFileSystemEntries(From(names[i])), To(names[i], round), false);
                        took[i] = own.Elapsed.TotalSeconds;
                    }
                    if (together) await Task.WhenAll(Enumerable.Range(0, names.Length).Select(One));
                    else for (int i = 0; i < names.Length; i++) await One(i);
                    double whole = clock.Elapsed.TotalSeconds;
                    // (every name is in its list, without a click)
                    var wanted = names.Select(name => Directory.GetFileSystemEntries(From(name)).Length).ToArray();
                    clock.Restart();
                    bool listed = await Until(() => panels.Select((panel, i) => panel.NamesForTest.Length == wanted[i]).All(same => same), 10000);
                    double after = clock.Elapsed.TotalMilliseconds;
                    answers.Dispose();
                    Say($"     {round}: {whole:F2} s ({string.Join(", ", names.Select((name, i) => $"{name} {took[i]:F2}"))}); listed {after:F0} ms later; {answers.Said}");
                    Check(listed, round + ": every item is in its list: " + string.Join(", ", panels.Select((panel, i) => $"{panel.NamesForTest.Length} of {wanted[i]}")));
                    return whole;
                }

                string[] flat = Directory.GetFiles(From("flat"));
                if (!only)
                {
                    await Copies("first", false);
                    double after = await Copies("one after another", false), at = await Copies("at once", true);
                    Say($"     four copies: one after another {after:F2} s, at once {at:F2} s");
                    foreach (string round in new[] { "one after another", "at once" })
                        foreach (string name in names)
                        {
                            string differs = Differs(From(name), To(name, round));
                            Check(differs == null, $"{round}: {name} is the same as the original" + (differs == null ? "" : ": " + differs));
                        }

                    // Two copies into one folder, and one more of the same files: nothing is written twice, nothing is lost.
                    string both = Path.Combine(root, "both");
                    Directory.CreateDirectory(both);
                    panels[0].Open(both);
                    await page.Settled();
                    string[] folders = Directory.GetDirectories(From("deep"));
                    using (var answers = new Answers(main.Dispatcher))
                    {
                        var clock = Stopwatch.StartNew();
                        await Task.WhenAll(PasteHere.Give(main, flat, both, false), PasteHere.Give(main, folders, both, false), PasteHere.Give(main, flat, both, false));
                        double took = clock.Elapsed.TotalSeconds;
                        bool listed = await Until(() => panels[0].NamesForTest.Length == flat.Length + folders.Length, 10000);
                        answers.Dispose();
                        Say($"     into one folder: {took:F2} s; {answers.Said}");
                        Check(listed && Directory.GetFiles(both, "*", SearchOption.AllDirectories).Length == 40000, $"two copies into one folder, and the first asked for again: {panels[0].NamesForTest.Length} items listed");
                    }
                }

                // A move of many files, both folders open.
                string goes = To("flat", "first"), moved = Path.Combine(root, "moved");
                Directory.CreateDirectory(moved);
                panels[0].Open(goes);
                panels[1].Open(moved);
                await page.Settled();
                bool movedAll = false;
                using (var answers = new Answers(main.Dispatcher))
                {
                    var clock = Stopwatch.StartNew();
                    await PasteHere.Give(main, Directory.GetFiles(goes), moved, true);
                    double took = clock.Elapsed.TotalSeconds;
                    bool listed = await Until(() => panels[0].NamesForTest.Length == 0 && panels[1].NamesForTest.Length == flat.Length, 10000);
                    answers.Dispose();
                    Say($"     a move of {flat.Length:N0} files: {took:F2} s; {answers.Said}");
                    string differs = Differs(From("flat"), moved);
                    movedAll = differs == null;
                    Check(listed && movedAll, "20,000 files moved: both lists know, and all of them are there" + (differs == null ? "" : ": " + differs));
                }
                using (var answers = new Answers(main.Dispatcher))
                {
                    var clock = Stopwatch.StartNew();
                    main.UndoForTest();
                    await Until(() => main.Works, 2000);
                    bool back = await Until(() => !main.Works, 60000) && Directory.GetFiles(goes).Length == flat.Length;
                    double took = clock.Elapsed.TotalSeconds;
                    answers.Dispose();
                    Say($"     Undo: {took:F2} s; {answers.Said}");
                    Check(movedAll && back && Differs(From("flat"), goes) == null, "Undo brings all of them back");
                }

                if (only) return all;
                // Stopped half way: no file is left that looks whole and is not.
                string half = Path.Combine(root, "half");
                Directory.CreateDirectory(half);
                panels[0].Open(half);
                await page.Settled();
                var running = PasteHere.Give(main, Directory.GetDirectories(From("deep")).Concat(Directory.GetFiles(From("large"))).ToArray(), half, false);
                await Until(() => Directory.GetFiles(half, "*", SearchOption.AllDirectories).Length > 2000, 20000);
                main.StopForTest();
                await running;
                int wrong = Directory.GetFiles(half, "*", SearchOption.AllDirectories).Count(path =>
                {
                    string name = path.Substring(half.Length), from = File.Exists(From("deep") + name) ? From("deep") + name : From("large") + name;
                    return !File.Exists(from) || new FileInfo(from).Length != new FileInfo(path).Length;
                });
                Check(wrong == 0, $"stopped half way, {Directory.GetFiles(half, "*", SearchOption.AllDirectories).Length} files are there, {wrong} of them not whole");
                long Memory() { using var me = Process.GetCurrentProcess(); return me.PrivateMemorySize64 >> 20; }
                long worked = Memory(), managed = GC.GetTotalMemory(false) >> 20;
                main.RestForTest();   // (as the click that starts a copy does)
                await Task.Delay(8000);
                Say($"     memory at the end {worked} MB ({managed} of it .NET's), some seconds later {Memory()} MB ({GC.GetTotalMemory(false) >> 20})");
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                TransferHere.Answer = null;
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
            Say(all ? "COPIES PASSED" : "COPIES FAILED");
            return all;
        }
    }
}
