using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The paths SpaceTide leaves out: one way to add any, each with what it hides and a cross, and Undo for as long as the page is open.
    public sealed partial class SettingsView
    {
        /// <summary>A path on the list, with what the open scan has under it.</summary>
        sealed class IgnoredItem
        {
            public string Path { get; set; }
            internal ItemSymbol Symbol;
            internal int Node = -1;    // not in the scan
            internal int Files;
            internal long Bytes;
            internal bool Inside;      // another path on the list hides it already
            public override string ToString() => Path;   // (what a screen reader calls its row)
        }

        IgnoredItem[] _ignored = Array.Empty<IgnoredItem>();
        (IgnoredPaths Rules, FileTree Scan, int Version, SizeMetric Sizes) _reckoned;   // what the numbers in the list were read for
        ListBox _ignoreList;
        TextBlock _ignoreCount, _ignoreUndone;
        Button _ignoreAdd, _ignoreClear, _ignoreMore;
        FrameworkElement _ignoreHead, _ignoreUndo, _ignoreEmpty;
        /// <summary>What was taken off since Settings was opened, the last on top, with the list as it was.</summary>
        readonly Stack<(string[] Before, string[] Taken)> _takenOff = new Stack<(string[], string[])>();

        // A long list shows its first paths and a button for more: the page has the one scroll bar, and each row costs memory.
        const int FirstIgnored = 100, MoreIgnored = 500;
        int _ignoreRows;

        void AddIgnoreList(Panel page)
        {
            _ignoreAdd = new Button { Margin = V.Space(right: 8) };
            _ignoreAdd.Click += (s, e) =>
            {
                var choice = ScanSetDialog.AddItems(_main, null, S.Exclusions.Paths, deleting: false, ignoring: true);
                if (!choice.Show()) return;
                var found = choice.Search.Result;
                AddIgnored(found.Scanned.Where(part => part.Tree.Version == part.Version).SelectMany(part => part.Nodes.Select(part.Tree.GetPath)).Concat(found.Items));
            };
            var box = new TextBox { MinWidth = 90, Tag = Words.Get("Type or paste a full path") };
            AutomationProperties.SetName(box, Words.Get("Full file or folder path"));
            var add = V.Button(Words.Get("Add path"), (s, e) => TakePath());
            add.Margin = V.Space(left: 8);
            add.IsEnabled = false;
            box.TextChanged += (s, e) => add.IsEnabled = !string.IsNullOrWhiteSpace(box.Text);
            box.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter || !add.IsEnabled) return;
                e.Handled = true;
                TakePath();
            };
            void TakePath()
            {
                if (IgnoredPaths.Normalize(box.Text) == null) _main.Toast(Words.Get(@"Enter a full file or folder path, such as C:\Photos."));
                else if (AddIgnored(new[] { box.Text })) box.Clear();
            }
            DockPanel.SetDock(add, Dock.Right);
            DockPanel.SetDock(_ignoreAdd, Dock.Left);

            _ignoreCount = V.Text("", weight: FontWeights.SemiBold);
            _ignoreCount.VerticalAlignment = VerticalAlignment.Center;
            _ignoreUndone = V.Text("", brush: V.Res("Text2"));
            var undo = V.Button(Words.Get("Undo"), (s, e) => PutBack(), "Chip", "IcUndo");
            _ignoreUndo = Pair(_ignoreUndone, undo);
            _ignoreClear = V.Button(Words.Get("Clear list"), (s, e) => TakeOff(S.Exclusions.Paths), "Chip");
            DockPanel.SetDock(_ignoreClear, Dock.Right);
            // (as wide as the rows, which scroll under it)
            _ignoreHead = new Border
            {
                Background = V.Res("CardBg"), MinHeight = 32, Margin = V.Space(-8, 10, -8, 2), Padding = V.Space(left: 8, right: 8), RenderTransform = new TranslateTransform(),
                Child = new DockPanel { Children = { _ignoreClear, new StackPanel { Orientation = Orientation.Horizontal, Children = { _ignoreCount, _ignoreUndo } } } }
            };
            Panel.SetZIndex(_ignoreHead, 1);

            var list = _ignoreList = new ListBox
            {
                SelectionMode = SelectionMode.Extended, Margin = V.Space(left: -8, right: -8, bottom: 6),
                ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(IgnoredRow)) }
            };
            AutomationProperties.SetName(list, Words.Get("Ignored paths"));
            // (a list that does not scroll by itself would keep the wheel from the page)
            list.PreviewMouseWheel += (s, e) =>
            {
                e.Handled = true;
                _scroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = _scroll });
            };
            // a row the keyboard goes to is not left under the line over the list
            list.RequestBringIntoView += (s, e) =>
            {
                if (e.TargetObject == list || e.TargetObject is not FrameworkElement part) return;
                e.Handled = true;
                double over = _ignoreHead.ActualHeight + 4, at = part.TranslatePoint(new Point(), list).Y;
                var row = e.TargetRect.IsEmpty ? new Rect(part.RenderSize) : e.TargetRect;
                list.BringIntoView(new Rect(0, at + row.Y - over, 1, row.Height + over));
            };
            // (the keyboard goes on with the row that comes in their place)
            void TakeSelected()
            {
                var picked = Selected();
                bool Stays(IgnoredItem item) => !picked.Contains(item.Path);
                var next = _ignored.Skip(list.SelectedIndex).FirstOrDefault(Stays) ?? _ignored.LastOrDefault(Stays);
                TakeOff(picked, next == null ? null : new[] { next.Path });
            }
            PathCopy.Attach<IgnoredItem>(list, item => item.Path, TakeSelected);
            list.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Delete) return;
                e.Handled = true;
                TakeSelected();
            };
            list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { if ((e.OriginalSource as Button)?.DataContext is IgnoredItem item) TakeOff(new[] { item.Path }); }));
            _ignoreRows = FirstIgnored;
            _ignoreMore = V.Button("", (s, e) =>
            {
                _ignoreRows += MoreIgnored;
                ShowIgnored();
            }, "Chip");
            _ignoreMore.HorizontalAlignment = HorizontalAlignment.Left;
            _ignoreMore.Margin = V.Space(bottom: 6);
            // the empty list looks as it does in Copy / Move and Delete
            var nothing = V.Nothing("IcShield", Words.Get("No ignored paths"), Words.Get("Right-click a file or folder and choose “Add to ignore list”."));
            nothing.Children.Add(V.Text(Words.Get("Ignoring a path never deletes it."), "EmptyText"));
            nothing.Children.Add(new TextBlock { Style = V.StyleOf("DropHint"), Foreground = V.Res("Text"), Margin = V.Space(top: 12) });
            nothing.Margin = V.Space(16, 13, 16, 15);
            _ignoreEmpty = new Grid { Margin = V.Space(top: 12, bottom: 6), Children = { new System.Windows.Shapes.Rectangle { Stroke = V.Res("BorderBrush"), StrokeDashArray = { 3, 3 }, RadiusX = 6, RadiusY = 6 }, nothing } };

            page.Children.Add(Section("Files and folders", Wide("Ignored paths", new StackPanel
            {
                Children = { new DockPanel { Children = { _ignoreAdd, add, box } }, _ignoreHead, list, _ignoreMore, _ignoreEmpty }
            }, "SpaceTide leaves these out everywhere. Nothing is deleted.")));
            FillIgnored();
        }

        /// <summary>The list as it is kept, at once; what each path hides follows, read off the window's thread.</summary>
        /// <param name="select">The rows to pick and to bring in sight; without it those that were picked stay so.</param>
        async void FillIgnored(ICollection<string> select = null)
        {
            var rules = S.Exclusions;
            var tree = AppState.I.Tree;
            var scan = tree?.LiveSession != null ? null : tree?.FullIndex;
            var sizes = tree?.Metric ?? default;
            var now = (rules, scan, scan?.Version ?? 0, sizes);
            bool known = _reckoned == now;
            if (!known) (_ignored, _reckoned) = (rules.Paths.Select(path => new IgnoredItem { Path = path }).ToArray(), default);
            ShowIgnored(select);
            if (known) return;
            var items = _ignored;
            if (scan != null && items.Length > 0)
                await Task.Run(() =>
                {
                    var tops = new HashSet<string>(rules.Tops, StringComparer.OrdinalIgnoreCase);
                    foreach (var item in items)
                    {
                        item.Inside = !tops.Contains(item.Path.TrimEnd('\\') + "\\");
                        int node = item.Node = scan.FindByPath(item.Path);
                        if (node >= 0) (item.Files, item.Bytes) = (scan.IsDir(node) ? scan.Files[node] : 1, SizeOf(scan, node, sizes));
                    }
                });
            if (items != _ignored) return;   // (changed again meanwhile)
            _reckoned = now;
            ShowIgnored(select);
        }

        /// <summary>By the size in use: a scan behind a filtered one still has the size it was opened with.</summary>
        static long SizeOf(FileTree scan, int node, SizeMetric sizes) => (sizes == SizeMetric.Logical ? scan.Size : scan.Alloc)[node];

        /// <summary>What fills each folder of the scan is known now, and with it the color of its icon (told on a background thread).</summary>
        void KindsReady(FileTree tree) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (tree == _reckoned.Scan && _ignoreList?.IsVisible == true) ShowIgnored();
        }));

        string[] Selected() => _ignoreList.SelectedItems.Cast<IgnoredItem>().Select(item => item.Path).ToArray();

        void ShowIgnored(ICollection<string> select = null)
        {
            RefreshPreview();
            if (_ignoreList == null) return;
            bool bring = select != null, keyboard = _ignoreList.IsKeyboardFocusWithin;
            select ??= Selected();
            int count = _ignored.Length;
            var scan = _reckoned.Scan;
            foreach (var item in _ignored) item.Symbol = item.Node < 0 ? ItemSymbol.ForPath(item.Path, !Path.HasExtension(item.Path)) : ItemSymbol.For(scan, item.Node, scan.GetName(item.Node));
            FitIgnoreHint();
            // (what was just added is in sight, however long the list was)
            _ignoreRows = Math.Max(_ignoreRows, Array.FindIndex(_ignored, item => select.Contains(item.Path)) + FirstIgnored);
            var rows = _ignored.Take(_ignoreRows).ToArray();
            _ignoreList.ItemsSource = rows;
            _ignoreMore.Content = string.Format(Words.Get("{0} more"), (count - rows.Length).ToString("N0"));
            Show(_ignoreMore, count > rows.Length);
            Show(_ignoreList, count > 0);
            Show(_ignoreEmpty, count == 0);
            Show(_ignoreHead, count > 0 || _takenOff.Count > 0);
            Show(_ignoreClear, count > 0);
            _ignoreCount.Text = count == 0 ? "" : ToolList.Count(count, "path", "paths");
            _ignoreUndone.Margin = V.Space(left: count == 0 ? 0 : 16, right: 8);
            _ignoreAdd.Style = V.StyleOf(count == 0 ? "AddItems" : "AddMore");
            Show(_ignoreUndo, _takenOff.Count > 0);
            if (_takenOff.Count > 0) _ignoreUndone.Text = string.Format(Words.Get("{0} removed"), ToolList.Count(_takenOff.Peek().Taken.Length, "path", "paths"));
            foreach (var item in rows.Where(item => select.Contains(item.Path))) _ignoreList.SelectedItems.Add(item);
            if (bring && _ignoreList.SelectedItem is object first)
            {
                _ignoreList.UpdateLayout();
                var row = _ignoreList.ItemContainerGenerator.ContainerFromItem(first) as ListBoxItem;
                row?.BringIntoView();
                if (keyboard) row?.Focus();
            }
            else if (keyboard && count == 0) _ignoreUndo.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }

        /// <summary>In a low window the sign of the empty list gives way, so that its words are in sight.</summary>
        void FitIgnoreHint()
        {
            if (_ignoreEmpty != null) _ignoreEmpty.MaxHeight = Math.Max(150, _scroll.ActualHeight - 190);
        }

        /// <summary>The line over the list, with its count, Undo and Clear list, stays in sight while the list scrolls.</summary>
        void KeepIgnoreHead()
        {
            if (_ignoreHead?.IsVisible != true) return;
            var place = ((UIElement)VisualTreeHelper.GetParent(_ignoreHead)).TranslatePoint((Point)VisualTreeHelper.GetOffset(_ignoreHead), (UIElement)_scroll.Content);
            ((TranslateTransform)_ignoreHead.RenderTransform).Y = Math.Max(0, _scroll.VerticalOffset - place.Y);
        }

        bool AddIgnored(IEnumerable<string> paths)
        {
            var before = S.Exclusions;
            var next = new IgnoredPaths(before.Paths.Concat(paths));
            if (next.Paths.Length == before.Paths.Length) _main.Toast(Words.Get("No new paths to ignore. See Settings → Ignore list."));
            else if (_main.SetExclusions(next)) FillIgnored(new HashSet<string>(next.Paths.Skip(before.Paths.Length)));
            else return false;
            return true;
        }

        void TakeOff(string[] paths, string[] then = null)
        {
            var before = S.Exclusions.Paths;
            if (paths.Length == 0 || !_main.SetExclusions(new IgnoredPaths(before.Except(paths, StringComparer.OrdinalIgnoreCase)))) return;
            _takenOff.Push((before, paths));
            FillIgnored(then);
        }

        /// <summary>What was taken off last is on the list again, where it was; what came since stays.</summary>
        void PutBack()
        {
            if (_takenOff.Count == 0) return;
            var (before, taken) = _takenOff.Peek();
            var kept = new HashSet<string>(S.Exclusions.Paths.Concat(taken), StringComparer.OrdinalIgnoreCase);
            if (!_main.SetExclusions(new IgnoredPaths(before.Where(kept.Contains).Concat(S.Exclusions.Paths)))) return;
            _takenOff.Pop();
            FillIgnored(taken);
        }

        /// <summary>Files and folders dropped anywhere on the section, or pasted there.</summary>
        void TakeDropsForIgnoreList()
        {
            bool Open() => !_searched && Shown.Key == "ignore";
            AllowDrop = true;
            DragOver += (s, e) =>
            {
                if (!Open()) return;
                DropPointer.Say(e, e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None, Words.Get("Add to ignore list"));
            };
            Drop += (s, e) =>
            {
                if (!Open()) return;
                e.Handled = true;
                if (FileDrop.Read(e.Data) is string[] paths) AddIgnored(paths);
            };
            PreviewKeyDown += (s, e) =>
            {
                if (!Open() || e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control || V.ClipboardPaths(e.OriginalSource is TextBoxBase) is not string[] { Length: > 0 } paths) return;
                e.Handled = true;
                AddIgnored(paths);
            };
        }

        /// <summary>One path: its icon, its name over the folder it is in, what it hides, and the cross that takes it off.</summary>
        sealed class IgnoredRow : DockPanel
        {
            public IgnoredRow() => DataContextChanged += (s, e) => Fill(DataContext as IgnoredItem);

            void Fill(IgnoredItem item)
            {
                Children.Clear();
                if (item == null) return;
                Margin = V.Space(8, 3, 2, 3);
                ToolTip = item.Path;
                void AtEnd(FrameworkElement part, int left)
                {
                    SetDock(part, Dock.Right);
                    part.VerticalAlignment = VerticalAlignment.Center;
                    part.Margin = V.Space(left: left);
                    Children.Add(part);
                }
                void Figure(string text, double width, string ink, FontWeight weight)
                {
                    var figure = V.Text(text, weight: weight);
                    Visuals.SetInk(figure, ink);   // (a picked row has its own)
                    figure.MinWidth = width;
                    figure.TextAlignment = TextAlignment.Right;
                    AtEnd(figure, 12);
                }
                var cross = new Button { Style = V.StyleOf("CloseButton"), ToolTip = Words.Get("Remove from list") };
                AutomationProperties.SetName(cross, string.Format(Words.Get("Remove {0}"), item.Path));
                AtEnd(cross, 8);
                if (item.Node >= 0)
                {
                    Figure(Format.Bytes(item.Bytes), 72, "Text", FontWeights.SemiBold);
                    Figure(ToolList.Count(item.Files, "file", "files"), 84, "Text2", FontWeights.Normal);
                }
                Children.Add(new ItemIcon { Symbol = item.Symbol, Margin = V.Space(right: 9), VerticalAlignment = VerticalAlignment.Center });
                string name = Path.GetFileName(item.Path), folder = FileTree.FolderOf(item.Path);
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new NameText { NameOfItem = name.Length > 0 ? name : item.Path } } };
                if (name.Length > 0) words.Children.Add(new PathText { Ink = "Muted", Path = folder, Margin = V.Space(top: 1) });
                Children.Add(words);
            }
        }

        /// <summary>How much of the open scan the list leaves out, and which paths make up most of it.</summary>
        FrameworkElement IgnorePreview(bool small)
        {
            var tree = AppState.I.Tree;
            if (tree == null || tree.LiveSession != null) return Scenes(small, Scene("Left out", Quiet(Words.Get("Applies to the next scan you open."))));
            var scan = tree.FullIndex;
            var found = _ignored.Where(item => item.Node >= 0 && !item.Inside).OrderByDescending(item => item.Bytes).ToArray();
            long left = found.Sum(item => item.Bytes), all = SizeOf(scan, scan.Root, tree.Metric);
            var figure = V.Text(Format.Bytes(left), size: small ? 20 : 28, weight: FontWeights.SemiBold);
            var about = V.Text(ToolList.Count(found.Sum(item => (long)item.Files), "file", "files") + ", " + string.Format(Words.Get("{0} of {1}"), Format.Percent(all == 0 ? 0 : left / (double)all), ScanSet.IsSet(tree.Target) ? Words.Label(tree.Target) : ScanSet.ShortName(tree.Target)), brush: V.Res("Text2"));
            about.Margin = V.Space(top: 2);
            var bar = new Grid { Height = 14, Margin = V.Space(top: 12, bottom: 10) };
            var legend = new WrapPanel();
            var parts = new List<(string, long, Brush, Action)>();
            int named = Math.Min(small ? 3 : 5, found.Length);
            for (int i = 0; i < named; i++)
            {
                // the color its icon has, fainter for each more of that color
                var ink = found[i].Symbol.Fill;
                int alike = found.Take(i).Count(item => item.Symbol.Fill == ink);
                if (alike > 0) (ink = ink.CloneCurrentValue()).Opacity = 1 / (1 + 0.6 * alike);
                parts.Add((Path.GetFileName(found[i].Path) is { Length: > 0 } name ? name : found[i].Path, found[i].Bytes, ink, null));
            }
            long others = found.Skip(named).Sum(item => item.Bytes);
            if (others > 0) parts.Add((Words.Get("Other"), others, V.Res("ItemInkSystem"), null));
            parts.Add((Words.Get("Everything else"), Math.Max(0, all - left), V.Res("Track"), null));
            V.Composition(bar, legend, parts);
            return Scenes(small, Scene("Left out", new StackPanel { Margin = V.Space(16, small ? 8 : 14, 16, small ? 4 : 10), Children = { figure, about, bar, legend } }));
        }
    }
}
