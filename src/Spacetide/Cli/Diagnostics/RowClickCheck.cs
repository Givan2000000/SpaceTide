#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        [DllImport("user32.dll", EntryPoint = "PostMessageW")] static extern bool PostClick(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// Every click on a folder's row in Explore opens or closes it, however quick the hand: with window messages as the mouse
        /// sends them, and the pointer where it is by the time they are read.  Writes <c>&lt;output&gt;.rows.txt</c>, which ends
        /// with ROW CLICKS PASSED.
        /// </summary>
        async Task<bool> CheckRowClicks(string output)
        {
            const int move = 0x200, press = 0x201, release = 0x202, pressAgain = 0x203;
            var report = new List<string>();
            void Check(bool ok, string what) => report.Add((ok ? "PASS  " : "FAIL  ") + what);
            var page = GetView<ExploreView>("explore");
            var list = page.TreeList;
            IntPtr window = new WindowInteropHelper(this).Handle;
            Cli.Walk.PointerOfMessages();
            Cli.Walk.KeysOfMessages();
            int drags = 0;
            // Once every message posted before is read: idle alone may come before them.
            const int mark = 0x8000 + 0x511;
            var marks = new Queue<TaskCompletionSource<bool>>();
            void Marked(ref MSG m, ref bool handled) { if (m.message == mark && marks.Count > 0) marks.Dequeue().TrySetResult(true); }
            ComponentDispatcher.ThreadFilterMessage += Marked;
            async Task Idle()
            {
                var read = new TaskCompletionSource<bool>();
                marks.Enqueue(read);
                PostClick(window, mark, IntPtr.Zero, IntPtr.Zero);
                await read.Task;
                await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle).Task;
            }

            void Send(int message, Point at, bool held)
            {
                var spot = ((HwndSource)PresentationSource.FromVisual(this)).CompositionTarget.TransformToDevice.Transform(at);
                PostClick(window, message, (IntPtr)(held ? 1 : 0), (IntPtr)(((int)Math.Round(spot.Y) << 16) | ((int)Math.Round(spot.X) & 0xFFFF)));
            }
            void Now(Point at, bool held) => Cli.Walk.Now(PointToScreen(at), held);
            async Task Move(Point at, bool held = false) { Now(at, held); Send(move, at, held); await Idle(); }

            TreeRow Row(int node) => list.Items.Cast<TreeRow>().First(r => r.Node == node);
            ListViewItem Item(int node) => (ListViewItem)list.ItemContainerGenerator.ContainerFromItem(Row(node));
            Point In(FrameworkElement part, double x, double y) => part.TranslatePoint(new Point(x, y), this);
            Point Name(int node)
            {
                var icon = Find<Controls.ItemIcon>(Item(node), _ => true);
                return In(icon, Reading.FromRight ? -12 : icon.ActualWidth + 12, icon.ActualHeight / 2);   // (the icon itself is never turned round)
            }
            Point Beside(int node) => In(Item(node), Item(node).ActualWidth - 30, Item(node).ActualHeight / 2);
            async Task Click(Point at, int hold = 80, bool again = false)
            {
                await Move(at);
                Now(at, true);
                Send(again ? pressAgain : press, at, true);
                await Task.Delay(hold);
                Now(at, false);
                Send(release, at, false);
                await Idle();
            }

            var usual = Settings.Current.Chart;
            // What happened in a case, for the ones that fail.
            var trace = new List<string>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            void Note(string what) => trace.Add($"{clock.ElapsedMilliseconds} {what}, pointer {System.Windows.Input.Mouse.GetPosition(list):0}, held by {System.Windows.Input.Mouse.Captured?.GetType().Name ?? "nobody"}, keys {System.Windows.Input.Keyboard.Modifiers}");
            string Names(System.Collections.IList rows) => string.Join(" + ", rows.Cast<TreeRow>().Select(r => r.Name));
            list.SelectionChanged += (s, e) => Note($"picked {Names(e.AddedItems)}, let go {Names(e.RemovedItems)}");
            list.PreviewMouseLeftButtonDown += (s, e) => Note($"press {e.ClickCount} at {e.Timestamp} on {(ListSelection.ItemAt(list, e)?.Content as TreeRow)?.Name}");
            list.PreviewMouseLeftButtonUp += (s, e) => Note($"release at {e.Timestamp} on {(ListSelection.ItemAt(list, e)?.Content as TreeRow)?.Name}");
            list.PreviewMouseMove += (s, e) => { if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) Note($"move at {e.Timestamp} to {e.GetPosition(list):0}, sent from {FileDrag.Pointer(list):0}"); };
            FileDrag.Dragged = (files, movable) => { drags++; Note("drag"); };
            foreach (var kind in new[] { ChartKind.Treemap, ChartKind.Sunburst })
            {
                page.ShowChart(kind);
                AppState.I.Navigate(AppState.I.Tree.Root);
                await Idle();
                var tree = AppState.I.Tree;
                var folders = list.Items.Cast<TreeRow>().Where(r => r.Depth == 1 && r.CanOpen && r.HasChildren).Select(r => r.Node).Take(2).ToArray();
                int a = folders[0], b = folders[1];
                async Task Fresh()
                {
                    await Task.Delay(620);   // (no double click with what was done before)
                    foreach (int node in folders) if (Row(node).IsExpanded) page.ToggleForTest(Row(node));
                    list.ScrollIntoView(Row(tree.Root));
                    drags = 0;
                    await Idle();
                }
                async Task Try(string what, Func<Task> act, bool opens = true, int dragged = 0, Func<bool> also = null)
                {
                    await Fresh();
                    trace.Clear();
                    await act();
                    await Idle();
                    bool open = Row(a).IsExpanded, other = Row(b).IsExpanded;
                    var picked = list.SelectedItems.Cast<TreeRow>().Select(r => r.Name).ToList();
                    Check(open == opens && !other && (dragged < 0 || drags == dragged) && (also == null ? !opens || picked.Count == 1 && picked[0] == Row(a).Name : also()),
                        $"{kind}: {what} (open {open}, the other {other}, drags {drags}, picked {string.Join(" + ", picked)})");
                    if (report.Last().StartsWith("FAIL")) report.AddRange(trace.Select(line => "          " + line));
                }

                foreach (bool beside in new[] { false, true })
                {
                    Point At(int node) => beside ? Beside(node) : Name(node);
                    string where = beside ? " beside the name" : " on the name";
                    await Try("a click" + where + " opens a folder", () => Click(At(a)));
                    await Try("a click held for most of a second" + where + " opens it", () => Click(At(a), 800));
                    await Try("a hand that slips a little in the click" + where + " still opens it", async () =>
                    {
                        var at = At(a);
                        await Move(at);
                        Now(at, true);
                        Send(press, at, true);
                        await Task.Delay(30);
                        await Move(at + new Vector(7, 3), held: true);
                        await Task.Delay(30);
                        Now(at + new Vector(7, 3), false);
                        Send(release, at + new Vector(7, 3), false);
                    });
                    await Try("a click" + where + " counts when the pointer is on another row before it is read", async () =>
                    {
                        Point at = At(a), away = At(b);
                        await Move(at);
                        Send(press, at, true);
                        Send(release, at, false);
                        Send(move, away, false);
                        Now(away, false);
                    });
                    await Try("... also when the press took long to answer", async () =>
                    {
                        Point at = At(a), away = At(b);
                        await Move(at);
                        void Busy(object s, SelectionChangedEventArgs e) { Send(release, at, false); Now(away, false); Send(move, away, false); System.Threading.Thread.Sleep(400); }
                        list.SelectedItem = Row(b);
                        await Idle();
                        list.SelectionChanged += Busy;
                        Now(at, true);
                        Send(press, at, true);
                        await Idle();
                        list.SelectionChanged -= Busy;
                    });
                    await Try("a click" + where + " counts when the list is renewed in the middle of it", async () =>
                    {
                        var at = At(a);
                        await Move(at);
                        Now(at, true);
                        Send(press, at, true);
                        await Idle();
                        tree.Version++;
                        AppState.I.NotifyDataChanged();
                        await Idle();
                        Now(at, false);
                        Send(release, at, false);
                    });
                    bool twice = false;
                    void Pressed(object s, System.Windows.Input.MouseButtonEventArgs e) => twice |= e.ClickCount == 2;
                    list.PreviewMouseLeftButtonDown += Pressed;
                    await Try("a double click" + where + " opens it once", async () =>
                    {
                        var at = At(a);
                        await Move(at);
                        // A busy layout can take longer than a double click. Queue both taps together.
                        Send(press, at, true);
                        Send(release, at, false);
                        Send(pressAgain, at, true);
                        Send(release, at, false);
                        Now(at, false);
                    });
                    list.PreviewMouseLeftButtonDown -= Pressed;
                    Check(twice, kind + ": the two taps" + where + " reached the list as a double click");
                    int right = 0;
                    await Try("ten clicks" + where + " open and close it five times", async () =>
                    {
                        for (int i = 0; i < 10; i++)
                        {
                            await Click(At(a), 60, again: i % 2 == 1);
                            if (Row(a).IsExpanded == (i % 2 == 0)) right++;
                            await Task.Delay(260);
                        }
                    }, opens: false, also: () => right == 10);
                    // (pulled beside the name it picks rows, or drags what was picked before; by the name see below)
                    if (beside) await Try("the button let go of far from the row, after a while, is no click" + where, async () =>
                    {
                        Point at = At(a), away = At(b) + new Vector(0, 200);
                        await Move(at);
                        Now(at, true);
                        Send(press, at, true);
                        await Task.Delay(700);
                        await Move(away, held: true);
                        Now(away, false);
                        Send(release, away, false);
                    }, opens: false, dragged: -1, also: () => true);
                }
                await Try("a folder pulled by its name is dragged and stays closed", async () =>
                {
                    Point at = Name(a);
                    await Move(at);
                    Now(at, true);
                    Send(press, at, true);
                    for (int i = 1; i <= 12; i++) { await Task.Delay(40); await Move(at + new Vector(4 * i, 3 * i), held: true); }
                    Now(at + new Vector(48, 36), false);
                    Send(release, at + new Vector(48, 36), false);
                }, opens: false, dragged: 1);
                await Try("the arrow opens it when the pointer is gone before the click is read", async () =>
                {
                    var arrow = Find<Button>(Item(a), part => part.IsVisible);
                    Point at = In(arrow, arrow.ActualWidth - 10, arrow.ActualHeight / 2), away = Beside(b);
                    await Move(at);
                    Send(press, at, true);
                    Send(release, at, false);
                    Send(move, away, false);
                    Now(away, false);
                }, also: () => true);
            }
            page.ShowChart(usual);
            FileDrag.Dragged = null;
            ComponentDispatcher.ThreadFilterMessage -= Marked;
            return FinishCheck(output + ".rows.txt", report, "ROW CLICKS", !report.Any(line => line.StartsWith("FAIL")));
        }
    }
}
#endif
