using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--keys next, letters, chart, all: what the keyboard shows of itself, for a picture.</summary>
        async Task ShowKeysForPicture(string what)
        {
            if (what == "next") ShowNext(KeyTable.Set == KeySet.Vim ? "g" : "Ctrl+K");
            if (what == "letters") ShowLetters();
            if (what == "all")
            {
                Dialogs.PictureIn = RootGrid;
                KeysDialog.Show(this);
            }
            if (what == "chart" && V.All<FrameworkElement>(ViewHost).FirstOrDefault(part => part is IKeyChart && part.IsVisible) is { } chart)
            {
                chart.Focus();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                foreach (var key in new[] { Key.Home, Key.Right, Key.Right }) Send(key);
            }
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        }

        /// <summary>A key pressed for a check: only this program knows of it.</summary>
        internal void PressForTest(Key key, ModifierKeys mods = 0, IInputElement on = null, bool processInput = false)
        {
            var was = new byte[256];
            GetKeyboardState(was);
            var keys = (byte[])was.Clone();
            foreach (var (mod, at, side) in new[] { (ModifierKeys.Control, 0x11, 0xA2), (ModifierKeys.Shift, 0x10, 0xA0), (ModifierKeys.Alt, 0x12, 0xA4) })
            {
                keys[at] = keys[side] = (byte)(mods.HasFlag(mod) ? 0x80 : 0);
                keys[side + 1] = 0;   // the right-hand key could be held too
            }
            // (while someone types in another window, Windows puts their keys over these with the next question for one)
            for (int i = 0; i < 20; i++)
            {
                SetKeyboardState(keys);
                if (Keyboard.Modifiers == mods) break;
            }
            try
            {
                // Tab needs WPF's normal input processing for focus traversal, with the same
                // temporary modifiers as the other checks. Otherwise Shift can reverse the run.
                if (processInput)
                {
                    InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this), Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                    return;
                }
                var at = (UIElement)(on ?? Keyboard.FocusedElement ?? this);
                foreach (var routed in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent })
                {
                    var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(at), Environment.TickCount, key) { RoutedEvent = routed };
                    at.RaiseEvent(press);
                    if (press.Handled) break;
                }
            }
            finally { SetKeyboardState(was); }
        }

        internal void UndoForTest() => Undo();
        internal void RestForTest() => RestLater();
        internal void StopForTest() { foreach (var card in _cards.ToArray()) card.Stop?.Invoke(); }

        /// <summary>--view explore --action keys-check: every set of keys on every page.  No key stands for two things, every command can be asked
        /// whether it is possible, the keys lead where they say, rows are marked one by one, and the keyboard reaches every part of a page.
        /// What would open a program, take the clipboard or change a file is not pressed.</summary>
        async Task<bool> CheckKeys(string output)
        {
            var report = new List<string>();
            bool ok = true;
            void Check(bool pass, string what) { ok &= pass; report.Add((pass ? "PASS " : "FAIL ") + what); }
            void Level(FrameworkElement part, string what)
            {
                var off = Cli.TextAlignCheck.Find(part, what);
                Check(off.Count == 0, what + ": keys and words are level" + string.Concat(off.Select(line => "\n       " + line)));
            }
            async Task Idle() { for (int i = 0; i < 2; i++) await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); }
            async Task Press(Key key, ModifierKeys mods = 0, IInputElement on = null)
            {
                PressForTest(key, mods, on);
                await Idle();
            }
            async Task Letters(string keys)
            {
                foreach (char letter in keys) await Press(Key.A + (char.ToUpperInvariant(letter) - 'A'), char.IsUpper(letter) ? ModifierKeys.Shift : 0);
            }
            // as Windows sends them: a press, the same one held, and a new one whose release before it another program got
            async Task CheckHeld()
            {
                var said = new List<string>();
                void Seen(object sender, KeyEventArgs e) { if (e.Key == Key.F23) { said.Add(e.Held() ? "held" : "new"); e.Handled = true; } }
                var window = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(Seen), true);
                try
                {
                    foreach (long down in new[] { 0x006E0001L, 0x406E0001L, 0x006E0001L })
                    {
                        PostMessage(window, 0x100, new IntPtr(0x86), new IntPtr(down));
                        await Idle();
                    }
                    PostMessage(window, 0x101, new IntPtr(0x86), new IntPtr(unchecked((int)0xC06E0001)));
                    await Idle();
                }
                finally { RemoveHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler(Seen)); }
                Check(string.Join(" ", said) == "new held new", "A held key is told from a new press: " + string.Join(" ", said));
            }
            var s = AppState.I;
            var explore = GetView<ExploreView>("explore");
            // every chart: the arrow keys reach all that lies side by side, Enter goes in, minus comes out, and the menu key opens a menu at the box
            // Tab around the whole page in reading order, including mirrored rows.
            async Task CheckTab(string page)
            {
                static UIElement Within(Panel panel, DependencyObject part)
                {
                    for (; part != null; part = VisualTreeHelper.GetParent(part)) if (VisualTreeHelper.GetParent(part) == panel) return part as UIElement;
                    return null;
                }
                static string Say(FrameworkElement part) => part.GetType().Name + " " + System.Windows.Automation.AutomationProperties.GetName(part) + " " + (part as ContentControl)?.Content;
                if (GetView(page) is Views.CommanderView panels)
                {
                    // (from list to list, as in every program of this kind; the rest of the page is reached with F6)
                    var lists = panels.PanelsForTest;
                    panels.PressPanel(lists[0]);
                    lists[0].ToList();
                    var went = new List<int>();
                    for (int i = 0; i < lists.Length; i++)
                    {
                        await Press(Key.Tab);
                        went.Add(Array.FindIndex(lists, list => list.ListHasKeys));
                    }
                    Check(lists.Length > 1 && went.SequenceEqual(Enumerable.Range(1, lists.Length).Select(i => i % lists.Length)), $"{page}: Tab goes from panel to panel and around: {string.Join(", ", went)}");
                    return;
                }
                BackBtn.Focus();
                var seen = new List<FrameworkElement>();
                var wrong = new List<string>();
                for (int i = 0; i < 300; i++)
                {
                    PressForTest(Key.Tab, processInput: true);
                    await Idle();
                    if (Keyboard.FocusedElement is not FrameworkElement at || seen.Contains(at)) break;
                    if (seen.LastOrDefault() is { } last)
                        for (var panel = V.Above<Panel>(at); panel != null; panel = V.Above<Panel>(VisualTreeHelper.GetParent(panel)))
                        {
                            if (panel is VirtualizingPanel || Within(panel, last) is not { } from || Within(panel, at) is not { } to) continue;
                            Rect Of(UIElement part) => new Rect(part.TranslatePoint(new Point(), panel), part.TranslatePoint(new Point(part.RenderSize.Width, part.RenderSize.Height), panel));
                            if (from != to && TabOrder.Before(Of(to), Of(from))) wrong.Add($"{Say(last)} -> {Say(at)}");
                            break;
                        }
                    seen.Add(at);
                }
                var missed = Descendants<ListBox>(HostInUse).Where(list => list.IsVisible && list.IsEnabled && list.HasItems && list.Focusable && !seen.Any(list.IsAncestorOf)).Select(list => list.Name).ToArray();
                Check(missed.Length == 0, $"{page}: Tab reaches every list with rows" + (missed.Length == 0 ? "" : ", but not " + string.Join(", ", missed)));
                Check(seen.Count > 6 && wrong.Count == 0, $"{page}: Tab goes through {seen.Count} parts in reading order" + (wrong.Count == 0 ? "" : ", but " + string.Join("; ", wrong)) + "\r\n     " + string.Join(", ", seen.Select(Say)));
            }
            async Task CheckCharts()
            {
                foreach (ChartKind kind in Enum.GetValues(typeof(ChartKind)))
                {
                    explore.ShowChart(kind);
                    await Idle();
                    await Task.Delay(120);
                    var chart = (IFolderChart)explore.ShownChartForTest;
                    var at = (UIElement)chart;
                    explore.Folders.Focus();
                    at.Focus();
                    await Idle();
                    if (chart.Pointed == default) Check(false, $"{kind}: the keyboard is seen as it comes to the chart");
                    if (!at.IsKeyboardFocused) { Check(false, $"{kind}: takes the keyboard"); continue; }
                    int folder = s.Folder;
                    var boxes = new Dictionary<int, Rect>();
                    chart.Boxes((node, box) => { if (box.Width > 0 && box.Height > 0) boxes[node] = boxes.TryGetValue(node, out var other) ? Rect.Union(other, box) : box; });
                    await Press(Key.Home);
                    int first = s.Selected;
                    var seen = new HashSet<int> { first };
                    var open = new Queue<int>(seen);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    int asked = 0;
                    while (open.Count > 0 && asked < 1200)
                    {
                        int from = open.Dequeue();
                        foreach (var way in new[] { Key.Left, Key.Right, Key.Up, Key.Down })
                        {
                            asked++;
                            int next = ChartKeys.Next(boxes, node => s.Tree.Parent[node], from, way);
                            if (seen.Add(next)) open.Enqueue(next);
                        }
                    }
                    double each = clock.Elapsed.TotalMilliseconds / Math.Max(1, asked);
                    int level = boxes.Count(box => Math.Min(box.Value.Width, box.Value.Height) >= 3 && s.Tree.Parent[box.Key] == s.Folder), reached = boxes.Count(box => Math.Min(box.Value.Width, box.Value.Height) >= 3 && s.Tree.Parent[box.Key] == s.Folder && seen.Contains(box.Key));
                    Check(first >= 0 && (reached == level || asked >= 1200), $"{kind}: the arrow keys reach {reached} of {level} boxes of the folder ({boxes.Count} on the chart, {each:0.00} ms for a key)" +
                        (reached == level ? "" : "\r\n     " + string.Join("\r\n     ", boxes.Where(box => s.Tree.Parent[box.Key] == s.Folder).Select(box => (seen.Contains(box.Key) ? "" : "NOT ") + s.Tree.ShownName(box.Key) + " " + box.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)))));
                    await Press(Key.Right);
                    if (s.Selected == first) await Press(Key.Down);
                    if (s.Selected == first) await Press(Key.Left);
                    Check(boxes.Count < 2 || s.Selected != first && at.IsKeyboardFocused, $"{kind}: an arrow key goes from {(first >= 0 ? s.Tree.ShownName(first) : "nothing")} to {(s.Selected >= 0 ? s.Tree.ShownName(s.Selected) : "nothing")} and the chart keeps the keyboard ({Keyboard.FocusedElement?.GetType().Name})");
                    var into = boxes.Keys.Where(node => s.Tree.IsDir(node) && s.Tree.ChildCount[node] > 0).ToList();
                    if (into.Count == 0) continue;
                    s.Select(into[0]);
                    await Idle();
                    await Press(Key.Enter);
                    Check(s.Folder == into[0] && at.IsKeyboardFocused, $"{kind}: Enter goes into {s.Tree.ShownName(into[0])}: {s.Tree.ShownName(s.Folder)}, {Keyboard.FocusedElement?.GetType().Name}");
                    for (int i = 0; i < 6 && s.Folder != folder; i++) await Press(Key.OemMinus);
                    Check(s.Folder == folder && at.IsKeyboardFocused, $"{kind}: minus comes out again: {s.Tree.ShownName(s.Folder)}");
                }
            }
            var pages = Pages.Concat(new[] { "settings", "about", "log", "scans", "errors", "notifications" }).ToArray();
            try
            {
                foreach (KeySet set in KeysDialog.Sets)
                {
                    SetKeys(set, set == KeySet.Commander);
                    var table = KeyTable;
                    var given = table.Commands.SelectMany(c => KeyTable.Split(c.KeysIn(set)).Select(key => (key, c))).ToList();
                    var twice = given.GroupBy(g => g.key).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                    Check(twice.Count == 0, $"{set}: each of its {given.Count} keys does one thing" + (twice.Count == 0 ? "" : ": twice " + string.Join(", ", twice)));
                    var cut = given.Where(g => table.Begins(g.key)).Select(g => g.key).ToList();
                    Check(cut.Count == 0, $"{set}: no key is the beginning of others" + (cut.Count == 0 ? "" : ": " + string.Join(", ", cut)));
                    var without = table.Commands.Where(c => c.Name != null && !table.Of(c).Any()).Select(c => c.Name).ToList();
                    report.Add($"  {set}: {table.Commands.Count(c => c.Name != null)} commands, without a key: {string.Join(", ", without)}");
                    var same = table.Commands.Where(c => c.Name != null).GroupBy(c => c.Group + "/" + c.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                    Check(same.Count == 0, $"{set}: no command stands in the list twice" + (same.Count == 0 ? "" : ": " + string.Join(", ", same)));
                    foreach (string page in pages)
                    {
                        ShowView(page);
                        // (which of its two lists Disk changes shows is known once it has read the history)
                        for (int i = 0; i < 1000 && page == "changes" && GetView<GrowthView>(page).Chart.Points.Count == 0; i++) await Task.Delay(5);
                        await Idle();
                        string failed = null;
                        foreach (var command in KeyTable.Commands)
                            try { _ = command.Ready; }
                            catch (Exception ex) { failed = command.Name + ": " + ex.Message; }
                        Check(failed == null, $"{set}, {page}: {KeyTable.Commands.Count(c => c.Name != null && c.Ready)} commands are possible" + (failed == null ? "" : ", asking failed at " + failed));
                        if (set != KeySet.Windows) continue;
                        // every part of the page is reached, and the keyboard can be seen there
                        var parts = Parts();
                        var reached = new HashSet<UIElement>();
                        for (int i = 0; i <= parts.Count; i++)
                        {
                            await Press(Key.F6);
                            foreach (var part in parts) if (part.IsKeyboardFocusWithin) reached.Add(part);
                        }
                        Check(reached.Count == parts.Count, $"{page}: F6 reaches {reached.Count} of {parts.Count} parts" + (reached.Count == parts.Count ? "" : ", not " + string.Join(", ", parts.Except(reached).Select(p => p.GetType().Name + " " + (p as FrameworkElement)?.Name))));
                        // (a list gets its rows a moment after its page opens: tried before, it would not be looked at)
                        for (int i = 0; i < 40 && Descendants<ListBox>(HostInUse).Any(list => list.IsVisible && list.Name == "List" && !list.HasItems); i++) await Task.Delay(50);
                        await Idle();
                        await CheckTab(page);
                        var buttons = V.All<Control>(RootGrid).Where(c => c.IsEnabled && c is System.Windows.Controls.Primitives.ButtonBase or Picker or TextBox).Count();
                        ShowLetters();
                        UpdateLayout();
                        int plates = _letters?.Count ?? 0;
                        var at = _letterPlates?.Children.OfType<Border>().Select(p => new Rect(Canvas.GetLeft(p), Canvas.GetTop(p), p.ActualWidth, p.ActualHeight)).ToList() ?? new List<Rect>();
                        int over = at.Where((a, i) => at.Skip(i + 1).Any(b => { var both = Rect.Intersect(a, b); return !both.IsEmpty && both.Width > 4 && both.Height > 4; })).Count();
                        Check(plates > 12 && over == 0, $"{page}: {plates} letters for {buttons} buttons and boxes, {over} over another");
                        EndTips();
                    }
                }

                SetKeys(KeySet.Windows, false);
                ShowView("explore");
                await Idle();
                var shown = Pages.Where(page => page != "commander").Take(10).ToArray();   // (the pages there were before it keep their digits)
                for (int i = 0; i < shown.Length; i++)
                {
                    await Press(i == 9 ? Key.D0 : Key.D1 + i, ModifierKeys.Alt);
                    Check(_current == shown[i], $"Alt+{(i + 1) % 10} opens {shown[i]}" + (_current == shown[i] ? "" : ", but " + _current));
                }
                foreach (string page in Pages) report.Add($"  {page}: {Tabs.KeyOf(_navMap[page])}");
                await Press(Key.Left, ModifierKeys.Alt);
                Check(_current == shown[8], "Alt+Left goes back a page: " + _current);
                await Press(Key.Right, ModifierKeys.Alt);
                Check(_current == shown[9], "Alt+Right goes forward again: " + _current);
                await Press(Key.Tab, ModifierKeys.Control);
                await Press(Key.Tab, ModifierKeys.Control | ModifierKeys.Shift);
                Check(_current == shown[9], "Ctrl+Tab and Ctrl+Shift+Tab: " + _current);

                // folders: in, up, back, forward
                ShowView("explore");
                await Idle();
                int root = s.Folder, folder = s.Tree.Children(root).First(n => s.Tree.IsDir(n));
                s.Open(folder);
                await Idle();
                await Press(Key.Up, ModifierKeys.Alt);
                Check(s.Folder == root, "Alt+Up goes up");
                await Press(Key.Left, ModifierKeys.Alt);
                Check(s.Folder == folder, "Alt+Left goes back a folder");
                await Press(Key.Right, ModifierKeys.Alt);
                Check(s.Folder == root, "Alt+Right goes forward again");
                await Press(Key.F, ModifierKeys.Control);
                Check(Keyboard.FocusedElement is TextBox, "Ctrl+F: the keyboard is in the search box");
                string before = _current;
                await Press(Key.C);
                await Press(Key.N);
                Check(_current == before && Keyboard.FocusedElement is TextBox, "letters typed in a box are no commands");

                // marking rows one by one
                var tree = explore.Folders;
                V.GoTo(tree, 1);
                await Idle();
                for (int i = 0; i < 3; i++) await Press(Key.Insert);
                Check(tree.SelectedItems.Count == 3, $"Explore: Insert three times marks {tree.SelectedItems.Count} rows");
                await Press(Key.Down);
                await Press(Key.Down);
                await Press(Key.Insert);
                Check(tree.SelectedItems.Count == 4, $"arrows go on without letting them go, and Insert adds one: {tree.SelectedItems.Count}");
                await Press(Key.Escape);
                Check(tree.SelectedItems.Count == 1, $"Esc lets them go: {tree.SelectedItems.Count}");
                ShowView("files");
                await Idle();
                var files = (RangeList)KeyList;
                V.GoTo(files, 0);
                await Idle();
                for (int i = 0; i < 3; i++) await Press(Key.Insert);
                Check(files.PickedCount == 3, $"Largest files: Insert three times marks {files.PickedCount} rows");
                V.GoTo(files, 6);
                await Idle();
                await Press(Key.Insert);
                Check(files.PickedCount == 4 && files.IsPicked(6), $"and a fourth further down: {files.PickedCount}");
                await Press(Key.A, ModifierKeys.Control | ModifierKeys.Shift);
                Check(files.PickedCount == files.Items.Count - 4 && !files.IsPicked(6), $"Ctrl+Shift+A turns the selection round: {files.PickedCount} of {files.Items.Count}");
                await Press(Key.Escape);
                Check(files.PickedCount == 1, $"Esc lets them go: {files.PickedCount}");
                var sort = HeaderSort.GetOf(files);
                await Press(Key.N, ModifierKeys.Control | ModifierKeys.Shift);
                Check(sort.Key == "name" && !sort.Descending, $"Ctrl+Shift+N sorts by name: {sort.Key}");
                await Press(Key.S, ModifierKeys.Control | ModifierKeys.Shift);
                Check(sort.Key == "size" && sort.Descending, $"Ctrl+Shift+S sorts by size, largest first: {sort.Key} {sort.Descending}");

                // Vim
                SetKeys(KeySet.Vim, false);
                foreach (var (keys, page) in new[] { ("gc", "changes"), ("gd", "delete"), ("gs", "settings"), ("ge", "explore"), ("gf", "files") })
                {
                    await Letters(keys);
                    Check(_current == page, $"Vim: {keys} opens {page}: {_current}");
                }
                files = (RangeList)KeyList;
                V.GoTo(files, 3);
                await Idle();
                await Letters("jjk");
                Check(files.SelectedIndex == 4, $"Vim: j j k from row 3 is row {files.SelectedIndex}");
                await Letters("G");
                Check(files.SelectedIndex == files.Items.Count - 1, $"Vim: G is the last row: {files.SelectedIndex} of {files.Items.Count}");
                await Letters("g");
                Check(_next != null && _begun == "g", "Vim: g shows what can follow");
                Level(_next, "What can follow g");
                await Letters("g");
                Check(files.SelectedIndex == 0 && _next == null, $"Vim: g g is the first row: {files.SelectedIndex}");
                await Letters("gx".Substring(0, 1));
                await Press(Key.Escape);
                Check(_next == null && _begun == "", "Vim: Esc ends what was begun");
                await Letters("q");
                Check(_current == "files" && files.SelectedIndex == 0, "Vim: a letter without a use does nothing");

                // Commander
                SetKeys(KeySet.Commander, true);
                await Idle();
                Check(KeyRow.IsVisible && KeyRow.ActualHeight > 18, $"Commander: the function keys are at the bottom, {KeyRow.ActualHeight:0} high");
                Level(KeyRow, "The function keys");
                var picture = Dialogs.PictureIn;
                Dialogs.PictureIn = RootGrid;
                KeysDialog.Show(this);
                await Idle();
                var card = (FrameworkElement)RootGrid.Children[RootGrid.Children.Count - 1];
                Level(card, "The window with all keys");
                RootGrid.Children.Remove(card);
                Dialogs.PictureIn = picture;
                ShowView("explore");
                await Idle();
                V.GoTo(explore.Folders, 2);
                await Idle();
                await Press(Key.Tab);
                Check(!explore.Folders.IsKeyboardFocusWithin, "Commander: Tab goes to the other part of the page: " + Keyboard.FocusedElement?.GetType().Name);
                await Press(Key.Tab, ModifierKeys.Shift);
                Check(explore.Folders.IsKeyboardFocusWithin, "Commander: and Shift+Tab comes back");
                await CheckCharts();
                ShowView("explore");
                await Idle();
                V.GoTo(explore.Folders, 2);
                await Idle();
                await Press(Key.F5);
                await CheckHeld();
                Check(_current == "copy", "Commander: F5 adds to Copy / Move: " + _current);
                Check(Words.Get("Press F5 to refresh the scan.").IndexOf("F5", StringComparison.Ordinal) < 0 && Words.Keyed("Ctrl+F5") == "Ctrl+F5", "Commander: texts name the key that refreshes there: " + Words.Get("Press F5 to refresh the scan."));
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally { SetKeys(KeySet.Windows, false); }
            report.Add(ok ? "KEYS PASSED" : "KEYS FAILED");
            File.WriteAllLines(output + ".keys.txt", report);
            return ok;
        }
    }
}
