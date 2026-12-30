using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Overview, how a place looks in Details or as a tile.
    public partial class HomeView
    {
        static WaterGauge Gauge(Place place)
        {
            FrameworkElement share = place.Used < 0 ? V.Icon(place.Icon, 28, V.Res("Muted"))
                : V.Text(place.UsedShare, size: 15, weight: FontWeights.SemiBold);
            share.HorizontalAlignment = HorizontalAlignment.Center;
            share.VerticalAlignment = VerticalAlignment.Center;
            share.ToolTip = place.UsedText;
            return new WaterGauge(place.Drive?.Letter ?? '\0', place.Used, share);
        }

        ListBoxItem Box(Place place)
        {
            var box = new ListBoxItem { Style = (Style)FindResource("PlaceBox") };
            var block = Block(place);
            if (place.Used >= 0)
            {
                var gauge = Gauge(place);
                gauge.Width = gauge.Height = 68;
                gauge.Margin = V.Space(12, 0, 10, 0);
                gauge.VerticalAlignment = VerticalAlignment.Center;
                block = new DockPanel { Children = { gauge, block } };
                box.MouseEnter += (s, e) => gauge.Sway();
            }
            box.Content = block;
            AutomationProperties.SetName(box, place.Name + ", " + place.Figure);
            return box;
        }

        /// <summary>The head of the second part of the list, as high as the list's own.</summary>
        ListBoxItem Heading(string text, int count)
        {
            var number = V.Text(count.ToString("N0"), brush: V.Res("Text2"));
            number.VerticalAlignment = VerticalAlignment.Center;
            var head = new Border
            {
                Style = V.StyleOf("PaneHead"), Padding = V.Space(21, 0, 9, 1), BorderThickness = new Thickness(0, Pane.Line, 0, 0),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = text, Style = V.StyleOf("PaneTitle") }, number } },
            };
            head.SetResourceReference(Border.BackgroundProperty, "BarBg");
            head.SetResourceReference(Border.BorderBrushProperty, "CardLine");
            var line = new ListBoxItem { IsEnabled = false, Focusable = false, Style = (Style)FindResource("PlaceBox"), Margin = V.Space(top: 22), Content = head };
            AutomationProperties.SetName(line, text);
            return line;
        }

        FrameworkElement Block(Place place)
        {
            var block = new StackPanel { Children = { NameLine(place) } };
            if (place.Used >= 0) block.Children.Add(UsedLine(place));
            block.Children.Add(Details(place));
            return block;
        }

        FrameworkElement NameLine(Place place)
        {
            var figure = new TextBlock { Text = place.Figure, Style = (Style)FindResource(place.Low ? "PlaceLowText" : "PlaceNameText"), Margin = V.Space(left: 14), ToolTip = place.FigureTip };
            DockPanel.SetDock(figure, Dock.Right);
            var name = new TextBlock { Text = place.Name, Style = (Style)FindResource("PlaceNameText"), ToolTip = place.NameTip ?? place.Name };
            var icon = V.Icon(place.Icon, 14, null);
            icon.SetBinding(Shape.FillProperty, new Binding(nameof(name.Foreground)) { Source = name });
            icon.Margin = V.Space(0, 1, 9, -1);
            var line = new Border { Style = (Style)FindResource("PlaceName"), Child = new DockPanel { Children = { figure, icon, name } } };
            if (place.Used >= 0) line.Padding = V.Space(5, 0, 7, 0);
            return line;
        }

        /// <summary>How full it is: the folders of an open scan in the colors of what fills them, the rest in one gray.</summary>
        FrameworkElement UsedLine(Place place)
        {
            var bar = new Grid { Height = 18, FlowDirection = FlowDirection.LeftToRight };
            bar.SetResourceReference(Panel.BackgroundProperty, "Track");
            // A file operation also refreshes the hidden drive cards. Wait until the bar
            // is on screen before reading the index for the colours of a whole drive.
            if (place.Whole && place.Drive != null && !IsVisible) bar.Loaded += Shown;
            else FillBar(bar, place);

            void Shown(object sender, RoutedEventArgs e)
            {
                bar.Loaded -= Shown;
                FillBar(bar, place);
            }

            var line = new Grid { Margin = V.Space(bottom: 2) };
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = "Used" });
            line.Children.Add(bar);
            var usage = V.Text(place.UsedText, "Caption");
            usage.ToolTip = place.UsedText;
            usage.Margin = V.Space(left: 10, right: 7);
            usage.HorizontalAlignment = HorizontalAlignment.Right;
            usage.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(usage, 1);
            line.Children.Add(usage);
            return line;
        }

        static void FillBar(Grid bar, Place place)
        {
            void Part(double share, Brush fill, string tip, int node = -1)
            {
                var part = new Border { Background = fill, ToolTip = tip };
                Grid.SetColumn(part, bar.ColumnDefinitions.Count);
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
                bar.Children.Add(part);
                if (node < 0) return;
                var tree = place.Tree;
                part.Margin = V.Space(right: 1);
                if (tree.Has(node, NodeFlags.Metadata)) return;
                part.ContextMenu = new ContextMenu();
                PathCopy.AddIgnore(part.ContextMenu, () => new[] { tree.GetPath(node) });
            }

            double left = place.Used;
            if (place.Whole && place.Drive != null)
            {
                var t = place.Tree;
                foreach (var (node, kind) in LargestByKind(t, place.Node, (long)(place.Drive.TotalBytes * 0.004)))
                {
                    double share = Math.Min(left, t.MetricOf(node) / (double)place.Drive.TotalBytes);
                    Part(share, kind == FileCategory.Folder ? Theme.Muted : Visuals.CategoryBrush(kind), t.GetName(node) + ": " + Format.Bytes(t.MetricOf(node)), node);
                    left -= share;
                }
            }
            if (left > 0) Part(left, Theme.Live(place.Low ? "Warning" : "RowBarFolder"), null);
            if (place.Used < 1) Part(1 - place.Used, null, null);
        }

        /// <summary>
        /// The large folders and files of a scan, those of one color beside each other.  A folder with many kinds of files in it says
        /// little: the large ones in it stand for it.
        /// </summary>
        static IEnumerable<(int Node, FileCategory Kind)> LargestByKind(FileTree t, int root, long least)
        {
            var found = new List<(int Node, FileCategory Kind)>();
            void Look(int folder)
            {
                for (int k = 0, start = t.ChildStart[folder]; k < t.ChildCount[folder]; k++)
                {
                    int node = t.ChildList[start + k], before = found.Count;
                    if (t.MetricOf(node) < least) break;
                    var kind = t.IsDir(node) ? FolderKinds.Of(t, node) : FileTypes.Of(t, node);
                    if (t.IsDir(node) && kind == FileCategory.Folder) Look(node);
                    if (found.Count == before) found.Add((node, kind));
                }
            }
            Look(root);
            return found.GroupBy(part => part.Kind).OrderBy(kind => kind.Key == FileCategory.Folder).ThenByDescending(kind => kind.Sum(part => t.MetricOf(part.Node))).SelectMany(kind => kind);
        }

        FrameworkElement Details(Place place)
        {
            var buttons = Buttons(place);
            buttons.Margin = V.Space(left: 12);
            bool group = place.Paths?.Length > 1;
            if (place.Drive != null || group)   // one line, so that all drives are seen at once; its settings are in its menu
            {
                var state = StatusLine(place);
                var device = Fact(place.Device, place.DeviceTip, "Text2");
                foreach (var text in new[] { state, device })
                {
                    text.Margin = V.Space(right: 12);
                    text.TextWrapping = TextWrapping.NoWrap;
                    text.TextTrimming = TextTrimming.CharacterEllipsis;
                    text.VerticalAlignment = VerticalAlignment.Center;
                }
                OneLine.SetDrop(device, 1);
                buttons.HorizontalAlignment = HorizontalAlignment.Right;
                if (!group) return new OneLine { Margin = V.Space(place.Used >= 0 ? 5 : 19, 4, 7, 6), Children = { state, device, buttons } };
                return new StackPanel
                {
                    Margin = V.Space(19, 2, 7, 8),
                    Children = { new OneLine { Margin = V.Space(bottom: 7), Children = { state, device } }, GroupActions(place, buttons) },
                };
            }
            var first = new DockPanel();
            DockPanel.SetDock(first, Dock.Top);
            if (place.Device != null) first.Children.Add(Fact(place.Device, place.DeviceTip, "Text2"));
            buttons.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(buttons, Dock.Right);
            var beside = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            AddLinks(beside, place);
            if (beside.Children.Count > 0)   // in the middle of the row
            {
                var last = (FrameworkElement)beside.Children[beside.Children.Count - 1];
                last.Margin = new Thickness(0, 0, last.Margin.Right, 0);
            }
            var status = StatusLine(place);
            if (beside.Children.Count == 0)   // (level with the button)
            {
                status.Margin = default;
                status.VerticalAlignment = buttons.VerticalAlignment = VerticalAlignment.Center;
                return new DockPanel { Margin = V.Space(19, 4, 7, 6), Children = { first, buttons, status } };
            }
            DockPanel.SetDock(status, Dock.Top);
            return new DockPanel { Margin = V.Space(19, 4, 7, 6), Children = { first, status, buttons, beside } };
        }

        static TextBlock Fact(string text, string tip, string ink)
        {
            var fact = V.Text(text, brush: V.Res(ink));
            fact.Margin = V.Space(bottom: 5);
            fact.TextWrapping = TextWrapping.Wrap;
            fact.ToolTip = tip ?? text;
            return fact;
        }

        /// <summary>What is known of its last scan; of a drive without one, how a scan will read it.</summary>
        static TextBlock StatusLine(Place place) => place.Unread ? Fact(place.Method, place.MethodTip, "Text2")
            : Fact(place.Status, (place.StatusTip ?? place.Status) + (place.MethodTip == null ? "" : "\n" + place.MethodTip), "Text");

        static void AddLinks(StackPanel facts, Place place)
        {
            if (place.Links.Count > 0)
            {
                var links = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var link in place.Links) links.Children.Add(link);
                facts.Children.Add(links);
            }
            foreach (var more in place.More) facts.Children.Add(more);
        }

        // A saved group has five actions. Keep the scan actions together and give them
        // their own row when the two groups would collide in a narrow tile or list.
        static FrameworkElement GroupActions(Place place, Panel buttons)
        {
            var links = new WrapPanel();
            foreach (var link in place.Links)
            {
                link.Margin = V.Space(right: 8, bottom: 4);
                links.Children.Add(link);
            }
            buttons.Margin = new Thickness();
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            return new GroupFooter { Children = { links, buttons } };
        }

        sealed class GroupFooter : Panel
        {
            bool _stack;
            protected override Size MeasureOverride(Size room)
            {
                var left = InternalChildren[0];
                var right = InternalChildren[1];
                var open = new Size(room.Width, double.PositiveInfinity);
                left.Measure(open);
                right.Measure(open);
                var a = left.DesiredSize;
                var b = right.DesiredSize;
                _stack = a.Width + b.Width > room.Width;
                return _stack ? new Size(Math.Max(a.Width, b.Width), a.Height + b.Height)
                    : new Size(a.Width + b.Width, Math.Max(a.Height, b.Height));
            }

            protected override Size ArrangeOverride(Size size)
            {
                var left = InternalChildren[0];
                var right = InternalChildren[1];
                double y = _stack ? left.DesiredSize.Height : 0;
                left.Arrange(new Rect(0, 0, _stack ? size.Width : left.DesiredSize.Width, left.DesiredSize.Height));
                right.Arrange(new Rect(size.Width - right.DesiredSize.Width, y, right.DesiredSize.Width, right.DesiredSize.Height));
                return size;
            }
        }

        static Panel Buttons(Place place)
        {
            Panel row = place.Paths?.Length > 1 ? new WrapPanel() : new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var button in place.Buttons)
            {
                // read out alone, "Scan again" does not say of what
                if (AutomationProperties.GetName(button).Length == 0) AutomationProperties.SetName(button, Place.Text(button).Trim() + ", " + place.Name);
                if (row.Children.Count > 0) button.Margin = V.Space(left: 8);
                row.Children.Add(button);
            }
            return row;
        }

        // ------------------------------------------------------------------ tiles

        FrameworkElement Tile(Place place)
        {
            var name = V.Text(place.Name, size: 15, weight: FontWeights.SemiBold);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.ToolTip = place.NameTip ?? place.Name;
            var icon = V.Icon(place.Icon, 15, V.Res("Text2"));
            icon.Margin = V.Space(0, 1, 10, -1);
            foreach (var part in new FrameworkElement[] { icon, name }) part.VerticalAlignment = VerticalAlignment.Center;
            var head = Band("Elevated", "HeadCorners", 0, new DockPanel { Height = 36, Children = { icon, name } });

            var words = new StackPanel();
            if (place.Figure.Length > 0)
            {
                var figure = V.Text(place.Figure, size: 19, weight: FontWeights.SemiBold);
                if (place.Low) figure.SetResourceReference(TextBlock.ForegroundProperty, "Warning");
                figure.TextWrapping = TextWrapping.Wrap;
                figure.Margin = V.Space(bottom: 3);
                figure.ToolTip = place.FigureTip ?? place.Figure;
                words.Children.Add(figure);
            }
            if (place.UsedText != null) words.Children.Add(Fact(place.UsedText, null, "Text"));
            if (place.Device != null) words.Children.Add(Fact(place.Device, place.DeviceTip, "Text2"));

            // a drive says how it will be read; its settings are in its menu
            var foot = new DockPanel();
            var buttons = Buttons(place);
            buttons.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(buttons, Dock.Right);
            bool group = place.Paths?.Length > 1;
            if (!group) foot.Children.Add(buttons);
            var status = StatusLine(place);
            if (place.Drive != null)
            {
                status.Margin = V.Space(right: 12);
                status.TextWrapping = TextWrapping.NoWrap;
                status.TextTrimming = TextTrimming.CharacterEllipsis;
                status.VerticalAlignment = VerticalAlignment.Center;
                foot.Children.Add(status);
            }
            else
            {
                words.Children.Add(status);
                foreach (var more in place.More) words.Children.Add(more);
                if (group) foot.Children.Add(GroupActions(place, buttons));
                else
                {
                    var links = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                    foreach (var link in place.Links)
                    {
                        link.Margin = V.Space(right: 8);
                        links.Children.Add(link);
                    }
                    foot.Children.Add(links);
                }
            }
            ((FrameworkElement)words.Children[words.Children.Count - 1]).Margin = new Thickness();
            var gauge = Gauge(place);
            var water = new WaterTile(head, gauge, words,
                Band("BarBg", "FootCorners", 1, new Border { Padding = V.Space(0, 8, 0, 8), Child = foot }));
            var tile = new Border { BorderThickness = new Thickness(1), Child = water };
            tile.MouseEnter += (s, e) => gauge.Sway();
            tile.SetResourceReference(Border.BackgroundProperty, "CardBg");
            tile.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            tile.SetResourceReference(Border.CornerRadiusProperty, "Radius6");
            return WithMenu(tile);
        }

        static Border Band(string back, string corners, double line, FrameworkElement content)
        {
            var band = new Border { Padding = V.Space(left: 14, right: 14), BorderThickness = new Thickness(0, line, 0, 0), Child = content };
            band.SetResourceReference(Border.BackgroundProperty, back);
            band.SetResourceReference(Border.BorderBrushProperty, "SectionLine");
            band.SetResourceReference(Border.CornerRadiusProperty, corners);
            return band;
        }

        FrameworkElement WithMenu(FrameworkElement tile)
        {
            tile.ContextMenu = new ContextMenu();
            tile.ContextMenuOpening += (s, e) => FillMenu(tile.ContextMenu, (Place)tile.Tag);
            return tile;
        }

        const double LeastTile = 300;

        void First_SizeChanged(object sender, SizeChangedEventArgs e) => SizeTiles();

        /// <summary>Up to four side by side and none narrower than it can be read; their tanks grow with the room there is.</summary>
        void SizeTiles()
        {
            int count = Tiles.Children.Count;
            var page = (StackPanel)First.Content;
            double width = page.ActualWidth, gap = Tiles.Gap;
            if (count == 0 || width <= 0) return;
            var tiles = Tiles.Children.Cast<Border>().Select(tile => (WaterTile)tile.Child).ToList();
            Tiles.MinItemWidth = Math.Max(Math.Max(LeastTile, tiles.Max(tile => tile.Least())), (width - 3 * gap) / 4 - 0.5);
            int columns = FillPanel.Columns(width, count, Tiles.MinItemWidth, double.PositiveInfinity, gap, true, out _), rows = (count + columns - 1) / columns;
            double others = page.Children.Cast<FrameworkElement>().Where(part => part != Tiles && part.Visibility == Visibility.Visible)
                .Sum(part => part.ActualHeight + part.Margin.Top + part.Margin.Bottom);
            double each = (First.ActualHeight - page.Margin.Top - page.Margin.Bottom - others - gap * (rows - 1)) / rows;
            foreach (var tile in tiles) tile.Grow(each);
            Tiles.InvalidateMeasure();
        }
    }
}
