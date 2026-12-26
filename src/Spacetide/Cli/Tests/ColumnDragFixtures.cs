using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Spacetide.UI;

namespace Spacetide.Cli
{
    static class ColumnDragFixtures
    {
        /// <summary>A line of controls that got too long, and is short again: what went to its menu comes back, and a text that has
        /// no room but for its dots says nothing.</summary>
        static void ShortLines(Action<bool, string> check)
        {
            Border Block(double width) => new Border { Width = width, Height = 20 };
            Border filters = Block(80);
            var group = new UI.Controls.OverflowGroup { Label = "Options" };
            group.Items.Add(filters);
            group.Items.Add(Block(80));
            var line = new UI.Controls.OneLine { Children = { group } };
            var host = new Border { Child = line };
            host.Measure(new Size(200, 30));
            host.Arrange(new Rect(0, 0, 200, 30));
            bool Folded(double width) { filters.Width = width; host.UpdateLayout(); return group.More.Visibility == Visibility.Visible; }
            bool usual = Folded(80), longer = Folded(140), again = Folded(80), twice = Folded(141), last = Folded(79);
            check(!usual && longer && !again && twice && !last,
                $"buttons that went to a menu while one of them was longer stand side by side again after it ({usual}, {longer}, {again}, {twice}, {last})");
            var text = new TextBlock { Text = "A long line of words about the drive", FontSize = 12, Margin = new Thickness(0, 0, 12, 0) };
            var fixedPart = Block(100);
            var facts = new UI.Controls.OneLine { Children = { text, fixedPart } };
            double Shown(double width) { facts.Measure(new Size(width, 30)); facts.Arrange(new Rect(0, 0, width, 30)); return text.DesiredSize.Width; }
            double wide = Shown(400), cut = Shown(180), none = Shown(120);
            check(wide > 120 && cut > 60 && cut <= 80 && none == 0, $"a text in a short line ends in dots, and goes where only the dots would be left ({wide:0}, {cut:0}, {none:0})");
        }

        /// <summary>A click on a heading changes the order and nothing else: every column stays as wide as it is, with the arrow in
        /// its heading, and what comes first in the new order has its room.</summary>
        static void Sorting(Action<bool, string> check)
        {
            const string name = "fixture-column-sort";
            var grid = new GridView();
            GridViewColumn Add(string label)
            {
                var column = new GridViewColumn { Header = label, Width = 60 };
                grid.Columns.Add(column);
                return column;
            }
            GridViewColumn first = Add("Name"), size = Add("Size"), when = Add("Last change");
            var rows = Enumerable.Range(0, 4000).ToArray();
            string Size(int row) => row > 3900 ? "1,023.99 KB" : "1 B";
            string When(int row) => row == 3999 ? "11 months ago" : "now";
            var list = new ListView { View = grid, ItemsSource = rows };
            GridColumns columns = null;
            int asked = 0;
            var sort = new HeaderSort(list, (key, descending) =>
            {
                asked++;
                list.ItemsSource = rows = (descending ? rows.OrderByDescending(row => row) : rows.OrderBy(row => row)).ToArray();
                columns.ContentChanged();
            }).Column(first, "name", false).Column(size, "size", true).Column(when, "when", true);
            columns = new GridColumns(list, name).Add(first, "name", min: 100)
                .Add(size, "size", min: 20, max: 200, texts: () => GridColumns.Sample(rows.Length).Select(i => Size(rows[i])))
                .Add(when, "when", min: 20, max: 200, texts: () => GridColumns.Sample(rows.Length).Select(i => When(rows[i]))).Fill(first);
            bool disabled = Settings.Disabled;
            try
            {
                Settings.Disabled = true;
                list.Measure(new Size(600, 240));
                list.Arrange(new Rect(0, 0, 600, 240));
                columns.ContentChanged();
                double[] Widths() => grid.Columns.Select(column => column.Width).ToArray();
                var before = Widths();
                bool same = true;
                foreach (string key in new[] { "size", "when", "name", "when" })
                    foreach (bool down in new[] { true, false })
                    {
                        sort.Choose(key, down);
                        same &= Widths().SequenceEqual(before) && grid.Columns.Count(column => ((string)column.Header).Length > HeaderSort.Title(column).Length) == 1;
                    }
                check(asked == 8 && same && before[1] > 80 && before[2] > 90,
                    $"sorting by another column moves none, and the rows from the end of the list had their room before ({string.Join(", ", before)} and {string.Join(", ", Widths())})");
                rows = Enumerable.Range(0, 3900).ToArray();
                columns.ContentChanged(sameList: true);
                check(Widths().SequenceEqual(before), "the columns of a list that rows were taken off stay as wide as they are");
                rows = Enumerable.Range(0, 100).ToArray();
                columns.ContentChanged();
                check(size.Width < before[1] && GridColumns.Sample(1).SequenceEqual(new[] { 0 }) && !GridColumns.Sample(0).Any() &&
                      GridColumns.Sample(4000).Last() == 3999 && GridColumns.Sample(4000).Count() == 150, "other rows have the columns fitted to them again");
                columns.GiveWay(when);
                ColumnFit.Save(name + ".columns", new Dictionary<string, double> { ["name"] = 100, ["when"] = 101 });
                columns.Choose(sort, first, column => true);
                check(grid.Columns.SequenceEqual(new[] { first, when }), "a table shows the columns that were chosen for it");
                columns.Detach();
                string late = null;
                try
                {
                    columns.ContentChanged();
                    list.Measure(new Size(900, 240));
                    list.Arrange(new Rect(0, 0, 900, 240));
                    list.UpdateLayout();
                }
                catch (Exception ex) { late = ex.Message; }
                check(late == null, "a page that was let go of while it read still fills its list" + (late == null ? "" : " - " + late));
            }
            finally
            {
                columns.Detach();
                Settings.Current.ColumnWidths.Remove(name + ".columns");
                Settings.Disabled = disabled;
            }
        }

        public static void Run(Action<bool, string> check)
        {
            ShortLines(check);
            Sorting(check);
            const string name = "fixture-column-share";
            var grid = new GridView();
            GridViewColumn Add(string label, double width)
            {
                var column = new GridViewColumn { Header = new GridViewColumnHeader { Content = label }, Width = width };
                grid.Columns.Add(column);
                return column;
            }
            var folder = Add("Name", 300);
            var bar = Add("Size proportion", 104);
            var size = Add("On disk", 78);
            var share = Add("% of location", 104);
            var files = Add("Files", 72);
            var figures = new[] { size, share, files };
            var list = new ListView { View = grid, ItemsSource = Enumerable.Range(0, 200).Select(i => "Folder " + i).ToArray() };
            Settings.Current.ColumnWidths[name] = "files:95,invalid:Infinity";
            var columns = new GridColumns(list, name)
                .Add(folder, "name", min: 156, max: 300, texts: () => new[] { new string('W', 200) })
                .Add(bar, "bar", min: 102)
                .Add(size, "size", min: 76, max: 240, texts: () => new[] { "5,373,795" }, semiBold: true)
                .Add(share, "share", min: 104, max: 128, texts: () => new[] { "100.00%" })
                .Add(files, "files", min: 62, max: 110, texts: () => new[] { "5,373,795" });
            double width = 760;
            void Layout()
            {
                list.Measure(new Size(width, 240));
                list.Arrange(new Rect(0, 0, width, 240));
                list.UpdateLayout();
                list.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            }
            T Find<T>(DependencyObject from) where T : DependencyObject
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
                {
                    var child = VisualTreeHelper.GetChild(from, i);
                    if (child is T found) return found;
                    if (Find<T>(child) is T deeper) return deeper;
                }
                return null;
            }
            Thumb Grip(GridViewColumn col)
            {
                var header = (GridViewColumnHeader)col.Header;
                return (Thumb)header.Template.FindName("PART_HeaderGripper", header);
            }
            double Edge(GridViewColumn col)
            {
                var header = (GridViewColumnHeader)col.Header;
                return header.TranslatePoint(new Point(header.ActualWidth, 0), list).X;
            }
            void Move(Thumb grip, GridViewColumn col, double to)
            {
                grip.RaiseEvent(new DragDeltaEventArgs(to - Edge(col), 0));
                Layout();
            }
            bool disabled = Settings.Disabled;
            try
            {
                Settings.Disabled = true;
                Layout();
                columns.ContentChanged();
                Layout();
                var scroll = Find<ScrollViewer>(list);
                double[] need = figures.Select(f => f.Width).ToArray();   // fitted to their figures
                double folderWidth = folder.Width, barWidth = bar.Width;
                check(scroll != null && scroll.ComputedVerticalScrollBarVisibility == Visibility.Visible && scroll.ScrollableWidth == 0 && folderWidth == 300,
                    "a table with compact defaults and both long and short names fits a wide viewport with a vertical scrollbar");

                var grip = Grip(bar);
                double start = Edge(bar);
                grip.RaiseEvent(new DragStartedEventArgs(0, 0));
                Move(grip, bar, start - 30);
                grip.RaiseEvent(new DragCompletedEventArgs(-30, 0, false));
                Layout();
                check(bar.Width == barWidth - 30 && folder.Width == folderWidth && figures.Select(f => f.Width).SequenceEqual(need),
                    "a narrower column in a scrollable table keeps its neighbours at their previous widths");

                start = Edge(bar);
                grip.RaiseEvent(new DragStartedEventArgs(0, 0));
                Move(grip, bar, start + 30);
                bool back = Math.Abs(Edge(bar) - start - 30) < 0.5;
                grip.RaiseEvent(new DragCompletedEventArgs(30, 0, true));
                Layout();
                check(back && bar.Width == barWidth - 30 && figures.Select(f => f.Width).SequenceEqual(need),
                    "a scrollable divider follows the pointer and restores its own width when canceled");

                width = 440;
                Layout();
                var lastGrip = Grip(files);
                double extent = scroll.ScrollableWidth;
                check(lastGrip.Visibility == Visibility.Visible && lastGrip.IsHitTestVisible && extent > 0 && files.Width == 95 &&
                    figures.Select(f => f.Width).SequenceEqual(need) && !ColumnFit.Load(name).ContainsKey("invalid"),
                    "all columns stay visible or scroll into view, and a saved last column width is restored");
                scroll.ScrollToRightEnd();
                Layout();
                check(Edge(files) > 0 && Edge(files) <= width && lastGrip.ActualWidth > 0,
                    "the rightmost divider can be reached by scrolling to the end");
                double lastStart = Edge(files);
                lastGrip.RaiseEvent(new DragStartedEventArgs(0, 0));
                Move(lastGrip, files, lastStart + 96);
                lastGrip.RaiseEvent(new DragCompletedEventArgs(96, 0, false));
                Layout();
                var saved = ColumnFit.Load(name);
                check(scroll.ScrollableWidth == extent + 96 && files.Width == 191 && folder.Width == folderWidth &&
                    bar.Width == barWidth - 30 && size.Width == need[0] && share.Width == need[1] &&
                    saved.Count == 2 && saved["files"] == 191 && saved["bar"] == bar.Width,
                    "resizing the last column expands the scrollbar and saves just that column");

                grid.Columns.Move(grid.Columns.IndexOf(share), grid.Columns.Count - 1);
                columns.ContentChanged();
                Layout();
                check(Grip(share).IsHitTestVisible && Grip(files).IsHitTestVisible && files.Width == 191 && share.Width == need[1],
                    "moving a column away from the end keeps its saved width and both dividers work");
                files.Width = double.NaN;
                Layout();
                check(files.Width <= 110 && !ColumnFit.Load(name).ContainsKey("files") && ColumnFit.Load(name).ContainsKey("bar"),
                    "automatic sizing clears only that column's saved width");

                scroll.ScrollToLeftEnd();
                Layout();
                var nameGrip = Grip(folder);
                nameGrip.RaiseEvent(new DragStartedEventArgs(0, 0));
                nameGrip.RaiseEvent(new DragDeltaEventArgs(24 - folderWidth, 0));
                nameGrip.RaiseEvent(new DragCompletedEventArgs(24 - folderWidth, 0, false));
                columns.ContentChanged();
                width = 1200;
                Layout();
                check(folder.Width == 24 && ColumnFit.Load(name)["name"] == 24 && nameGrip.IsHitTestVisible,
                    "Name can shrink to the resize handle and keeps that width through new content and a wider window");
                folder.Width = double.NaN;
                Layout();
                check(folder.Width == folderWidth && !ColumnFit.Load(name).ContainsKey("name"),
                    "double-clicking a manual Name width restores its capped automatic width and clears the override");
            }
            finally
            {
                columns.Detach();
                Settings.Current.ColumnWidths.Remove(name);
                Settings.Disabled = disabled;
                Settings.Current.Apply();
            }
        }
    }
}
