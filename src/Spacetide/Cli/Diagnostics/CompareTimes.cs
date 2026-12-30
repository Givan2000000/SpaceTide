using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // --render x.png --view commander --action compare-times [--files 4578525] [--other 321923]: two made-up drives side by side,
    // held in memory: how long the comparison, Swap, the filters and the orders of the list take, and how long each holds the window.
    // Writes x.png.compare.txt.
    public partial class MainWindow
    {
        /// <summary>Two folders in one scan: files of a few sizes and kinds, some of the second the same as in the first, some changed.</summary>
        static (FileTree Tree, int Left, int Right) MadeUpPair(int first, int second, int same, int changed)
        {
            string[] words = { "Summer", "invoice", "IMG", "Lisbon harbor", "backup", "report", "notes", "scan", "holiday", "budget" };
            string[] kinds = { ".jpg", ".txt", ".pdf", ".mp4", ".docx", ".dll", ".png", ".zip" };
            const int each = 12;   // (a drive has about so many files in a folder)
            int nodes = first + second + (first + second) / each + 5000;
            var builder = new TreeBuilder(nodes, (int)Math.Min(int.MaxValue, nodes * 30L), false);
            int root = builder.AddNode(-1, @"X:\Made up", NodeFlags.Directory);
            long now = new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
            int Fill(string name, int count, int salt)
            {
                int side = builder.AddNode(root, name, NodeFlags.Directory), top = side, above = side, folder = side;
                for (int i = 0; i < count; i++)
                {
                    // (the first ones of both folders are at the same places)
                    bool both = i < same + changed;
                    string own = both ? "" : salt == 0 ? "a" : "b";
                    if (i % (each * 256) == 0) top = builder.AddNode(side, words[i / each % words.Length] + own + i, NodeFlags.Directory);
                    if (i % (each * 16) == 0) above = builder.AddNode(top, "part " + own + i, NodeFlags.Directory);
                    if (i % each == 0) folder = builder.AddNode(above, words[i / each % words.Length] + " " + own + i, NodeFlags.Directory);
                    int mixed = (int)((uint)((i + (both ? 0L : salt)) * 2654435761L) >> 8);
                    int file = builder.AddNode(folder, words[mixed % words.Length] + own + "_" + i + kinds[(mixed >> 4) % kinds.Length], NodeFlags.None);
                    builder.Size[file] = builder.Alloc[file] = (1L << (mixed >> 7) % 26) + mixed % 1000 + (both && i >= same ? salt : 0);
                    builder.Modified[file] = now - mixed * 1000000L;
                }
                return side;
            }
            int left = Fill("Left", first, 0), right = Fill("Right", second, 77);
            var tree = FileTree.Build(builder, root, @"X:\Made up");
            return (tree, left, right);
        }

        async Task<bool> CompareTimes(string output)
        {
            int first = int.Parse(Arg("--files") ?? "4578525"), second = int.Parse(Arg("--other") ?? "321923");
            var lines = new List<string>();
            var clock = Stopwatch.StartNew();
            var (tree, left, right) = MadeUpPair(first, second, 1164, 12);
            lines.Add($"{tree.Count:N0} entries made in {clock.ElapsedMilliseconds:N0} ms; {Environment.ProcessorCount} processors");
            FolderMatch match = null;
            double best = double.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                clock.Restart();
                match = await Task.Run(() => FolderMatch.Of(tree, left, right, CancellationToken.None));
                best = Math.Min(best, clock.Elapsed.TotalMilliseconds);
            }
            lines.Add($"compared by name, size and last change: {best:N0} ms (the best of 3); {match.Same:N0} same, {match.Changed:N0} changed, {match.OnlyLeft:N0} and {match.OnlyRight:N0} in one only");
            bool right1 = match.Same == 1164 && match.Changed == 12 && match.OnlyLeft == first - 1176 && match.OnlyRight == second - 1176;

            var view = GetView<CompareView>(CompareView.Page);
            new CompareWindow(this, view);
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            var list = view.Lines;
            async Task Time(string what, Action act)
            {
                GC.Collect();
                await Task.Delay(300);
                var ticking = Stopwatch.StartNew();
                using var holds = new Holds(Dispatcher, ticking);
                // (handed over as a click is: what it does at once is a piece of work of the window's thread)
                await Dispatcher.InvokeAsync(act);
                while (!list.IdleForTest) await Task.Delay(1);
                double there = ticking.Elapsed.TotalMilliseconds;
                await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                lines.Add($"  {what,-44}{there,8:N0} ms until it is there, the window held for at most {holds.Pieces.Select(piece => piece.Ms).DefaultIfEmpty().Max(),6:N0} ms   {list.List.Items.Count,10:N0} lines");
            }
            await Time("shown", () => view.ShowForTest(tree, match));
            void Swap() => list.SwapBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await Time("Swap", Swap);
            bool swapped = match.OnlyRight == first - 1176 && match.OnlyLeft == second - 1176 && match.LeftBytes < match.RightBytes;
            await Time("Swap back", Swap);
            await Time("what it says, again (after Check contents)", list.ShowMatch);
            await Time("only the same", () => list.OnlyForTest(SameOrNot.Same));
            await Time("only left", () => list.OnlyForTest(SameOrNot.OnlyLeft));
            await Time("all", () => list.OnlyForTest(null));
            await Time("typed: *.mp4", () => view.TypeForTest("*.mp4"));
            await Time("typed: report", () => view.TypeForTest("report"));
            await Time("the box emptied", () => view.TypeForTest(""));
            await Time("by size", () => list.SortForTest("left-size", true));
            await Time("by last change", () => list.SortForTest("left-date", true));
            await Time("Swap, by last change", Swap);
            await Time("Swap back", Swap);
            await Time("by name", () => list.SortForTest("left", false));
            await Time("Swap, by name", Swap);
            using (var self = Process.GetCurrentProcess()) lines.Add($"memory: {self.PrivateMemorySize64 >> 20:N0} MB, at most {self.PeakPagedMemorySize64 >> 20:N0} MB");
            lines.Add(right1 && swapped ? "COMPARE PASSED" : "COMPARE FAILED");
            File.WriteAllLines(output + ".compare.txt", lines);
            return right1 && swapped;
        }
    }
}

namespace Spacetide.UI.Views
{
    internal sealed partial class CompareView
    {
        internal void ShowForTest(FileTree tree, FolderMatch match)
        {
            _lines.Show(_tree = tree, match, TimeSpan.FromSeconds(1));
            _lines.Visibility = Visibility.Visible;
        }

        internal void TypeForTest(string words) => _box.Text = words;
    }

    public partial class FolderCompare
    {
        internal bool IdleForTest => !_filtering.Working;
        internal string ToldForTest => Note.Visibility == Visibility.Visible ? V.All<System.Windows.Controls.TextBlock>(Note).Select(words => new System.Windows.Documents.TextRange(words.ContentStart, words.ContentEnd).Text).Last() : null;

        /// <summary>What the bar over the list stands for.</summary>
        internal long BarBytesForTest => _tiles.Sum(tile => tile.Bytes);

        internal void OnlyForTest(SameOrNot? only)
        {
            _only = only;
            Fill();
        }

        internal void SortForTest(string key, bool descending)
        {
            _sort.Set(key, descending);
            Fill();
        }
    }
}
