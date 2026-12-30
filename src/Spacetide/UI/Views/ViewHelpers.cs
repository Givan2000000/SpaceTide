using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    /// <summary>Small factory helpers that keep the code-built parts of the views consistent with the theme.</summary>
    static class V
    {
        public static Brush Res(string key) => Theme.Live(key);   // follows theme switches (see Theme.Live)
        public static Style StyleOf(string key) => (Style)Application.Current.FindResource(key);

        /// <summary>The key is still held down from before. WPF alone also says so of a new press, when another program got the last
        /// release: after an Enter that opened one.</summary>
        internal static bool Held(this KeyEventArgs e) =>
            e.IsRepeat && ((long)System.Windows.Interop.ComponentDispatcher.CurrentKeyboardMessage.lParam & 1 << 30) != 0;

        /// <summary>The size of something in a scan. The space of a file with several names (hard links) is counted at one of them;
        /// the others share it, and <see cref="SharedNote"/> says so.</summary>
        internal static string SizeOf(FileTree tree, int node) => tree.Has(node, NodeFlags.LinkDuplicate) ? Words.Get("Shared") : Format.Bytes(tree.MetricOf(node));
        internal static string SharedNote(FileTree tree, int node) =>
            tree.Has(node, NodeFlags.LinkDuplicate) ? Words.Get("This file has more than one name (hard links). Its space is counted once, at another of its names.") : null;

        /// <summary>The first list on show in here that can be used, or null.</summary>
        internal static ListBox FirstList(DependencyObject within)
        {
            if (within is UIElement { IsVisible: false } || within is ListBox { IsEnabled: false }) return null;
            if (within is ListBox { Focusable: true } list) return list;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(within); i++)
                if (FirstList(VisualTreeHelper.GetChild(within, i)) is ListBox found) return found;
            return null;
        }

        /// <summary>Everything of a kind that can be seen in there, in the order of the page.</summary>
        internal static IEnumerable<T> All<T>(DependencyObject within) where T : UIElement
        {
            for (int i = 0; within != null && i < VisualTreeHelper.GetChildrenCount(within); i++)
            {
                var child = VisualTreeHelper.GetChild(within, i);
                if (child is UIElement { IsVisible: false }) continue;
                if (child is T found) yield return found;
                foreach (var inner in All<T>(child)) yield return inner;
            }
        }

        /// <summary>What a click or the pointer is on, as something drawn: for a piece of a text, the text it is in.</summary>
        internal static Visual Seen(object hit)
        {
            var at = hit as DependencyObject;
            while (at is ContentElement) at = LogicalTreeHelper.GetParent(at);
            return at as Visual;
        }

        /// <summary>What of this kind it is in; null for none.</summary>
        internal static T Above<T>(DependencyObject part) where T : DependencyObject
        {
            for (; part != null; part = VisualTreeHelper.GetParent(part))
                if (part is T found) return found;
            return null;
        }

        /// <summary>The keyboard goes to the row at this place, which is chosen by it.</summary>
        internal static void GoTo(ListBox list, int place)
        {
            var rows = list?.ItemsSource as System.Collections.IList ?? list?.Items;
            if (rows == null || rows.Count == 0) return;
            place = Math.Min(place, rows.Count - 1);
            list.SelectedIndex = place;
            list.ScrollIntoView(rows[place]);
            list.UpdateLayout();
            (list.ItemContainerGenerator.ContainerFromIndex(place) as UIElement)?.Focus();
        }

        /// <summary>Takes a list to one of its rows: it comes to the top, as far as enough rows follow, so what it holds is in sight.</summary>
        /// <param name="stay">It was chosen beside the list, such as on its map: the list stays where it is while the row is in sight.</param>
        /// <param name="below">How far below the top of the list it is to begin.</param>
        internal static void ToTop(ListBox list, int place, bool stay = false, double below = 0)
        {
            if (place < 0 || place >= list.Items.Count) return;
            if (list.IsVisible) list.UpdateLayout();
            var scroll = list.IsVisible ? GridColumns.ScrollOf(list) : null;
            bool seen = false;
            if (scroll == null || stay && Place() != null && seen)
            {
                list.ScrollIntoView(list.Items[place]);
                return;
            }
            scroll.ScrollToVerticalOffset(place * Controls.LazyRows.RowIn(scroll, list.Items.Count) - below);
            list.UpdateLayout();
            if (Place() == null)   // (rows of several heights)
            {
                list.ScrollIntoView(list.Items[place]);
                list.UpdateLayout();
            }
            if (Place() is double off && Math.Abs(off - below) > 0.5) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + off - below);

            // how far below the top of the list it is; null while the list has not made it
            double? Place()
            {
                if (list.ItemContainerGenerator.ContainerFromIndex(place) is not FrameworkElement { IsVisible: true } row || Above<ScrollContentPresenter>(row) is not { } room) return null;
                double top = row.TranslatePoint(new Point(), room).Y;
                seen = top > -row.ActualHeight && top < room.ActualHeight;
                return top;
            }
        }

        /// <summary>All of a list's row can be seen.</summary>
        internal static bool InSight(FrameworkElement row) => row.IsVisible && Above<ScrollContentPresenter>(row) is { } room &&
            row.TranslatePoint(new Point(), room).Y is var top && top > -1 && top + row.ActualHeight < room.ActualHeight + 1;

        static readonly object NoTip = new object();
        static readonly DependencyProperty UsualTipProperty = DependencyProperty.RegisterAttached("UsualTip", typeof(object), typeof(V));

        /// <summary>Greys a control while something is at work, with the reason in its tip where there is one (null: its own tip again).</summary>
        internal static void Hold(FrameworkElement control, bool busy, string why)
        {
            control.IsEnabled = !busy && why == null;
            if (why != null)
            {
                if (control.GetValue(UsualTipProperty) == null)
                {
                    var own = control.ReadLocalValue(FrameworkElement.ToolTipProperty);
                    control.SetValue(UsualTipProperty, own == DependencyProperty.UnsetValue ? NoTip : own);   // (to set "unset" would set nothing)
                }
                control.ToolTip = why;
                ToolTipService.SetShowOnDisabled(control, true);
            }
            else if (control.GetValue(UsualTipProperty) is object usual)
            {
                if (usual == NoTip) control.ClearValue(FrameworkElement.ToolTipProperty);
                else control.SetValue(FrameworkElement.ToolTipProperty, usual);
                control.ClearValue(UsualTipProperty);
            }
        }

        static (string Name, string Text) _pressed;

        /// <summary>
        /// The second press of a double click counts only for the button the first one was made on. Where Stop, "Back to the
        /// list" or Undo gives its place to another button, or a button takes another meaning, a double click would press that too.
        /// (By name and text: the crosses of a list are one button, and can be pressed quickly one after the other.)
        /// </summary>
        internal static void OneButtonAClick(object sender, MouseButtonEventArgs e)
        {
            var button = (Button)sender;
            var pressed = (button.Name, button.Content as string);
            if (e.ClickCount == 1) _pressed = pressed;
            else if (pressed != _pressed) e.Handled = true;
        }

#if TESTS
        /// <summary>For the checks: what is copied, without touching the clipboard of this PC.</summary>
        internal static IDataObject Copied;
#endif

        /// <summary>What is copied; null while another program holds the clipboard.</summary>
        internal static IDataObject CopiedData()
        {
#if TESTS
            if (Copied != null) return Copied;
#endif
            try { return System.Windows.Clipboard.GetDataObject(); }
            catch (System.Runtime.InteropServices.ExternalException) { return null; }
        }

        /// <summary>The files and folders that are copied, or the paths copied as text; null where there are none.</summary>
        /// <param name="typing">Text goes to the box that is typed in.</param>
        public static string[] ClipboardPaths(bool typing)
        {
            try
            {
                return ClipboardPaths(CopiedData(), typing);
            }
            catch { return null; }   // another program can hold the clipboard
        }

        /// <summary>The paths copied as text, and nothing but these; null where files are copied themselves.</summary>
        internal static string[] ClipboardPathNames()
        {
            try
            {
                var data = CopiedData();
                return data == null || data.GetDataPresent(DataFormats.FileDrop) ? null : ScanSet.PathsIn(data.GetData(DataFormats.UnicodeText) as string, whole: true);
            }
            catch { return null; }
        }

        public static string ClipboardText()
        {
            try { return Clipboard.GetText(); }
            catch { return null; }
        }

        internal static string[] ClipboardPaths(IDataObject data, bool typing)
        {
            if (FileDrop.Read(data) is string[] paths) return paths;
            return typing ? null : ScanSet.PathsIn(data?.GetData(DataFormats.UnicodeText) as string);
        }

        // WPF takes doubles. Keep the whole-number layout values compact at each call site.
        public static Thickness Space(int left = 0, int top = 0, int right = 0, int bottom = 0) =>
            new Thickness(left, top, right, bottom);

        public static TextBlock Text(string text) => Text(text, null);

        public static TextBlock Text(string text, string style)
        {
            var tb = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis };
            if (style != null) tb.Style = StyleOf(style);
            return tb;
        }

        public static TextBlock Text(string text, string style = null, double size = 0, Brush brush = null, FontWeight? weight = null)
        {
            var tb = Text(text, style);
            if (size > 0) tb.FontSize = size;
            if (brush != null) tb.Foreground = brush;
            if (weight.HasValue) tb.FontWeight = weight.Value;
            return tb;
        }

        /// <summary>An icon.  Beside words it stands one unit under the middle of their line, where the middle of the letters is:
        /// 1 above it and -1 below in its margin, as the styles have it.</summary>
        public static Path Icon(string key, double size, Brush fill) =>
            new Path { Data = Visuals.Icon(key), Width = size, Height = size, Stretch = Stretch.Uniform, Fill = fill, VerticalAlignment = VerticalAlignment.Center };

        /// <summary>The sign or arrow on a button: in the ink of its words, whatever the button is showing, and quieter than they are.</summary>
        internal static Path SignOn(System.Windows.Controls.Primitives.ButtonBase button, string key, double size)
        {
            var sign = Icon(key, size, null);
            sign.Opacity = 0.7;
            sign.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { Source = button });
            return sign;
        }

        public static Button Button(string text, RoutedEventHandler click, string style = null, string icon = null)
        {
            var b = new Button();
            if (style != null) b.Style = StyleOf(style);
            if (icon != null)
            {
                // the icon and the label take the button's colour (red on a Danger button, dark on the Primary one)
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                var ic = Icon(icon, 13, null);
                ic.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
                sp.Children.Add(ic);
                if (text != null)   // (without one, whoever makes it names it for a screen reader)
                {
                    ic.Margin = Space(top: 1, bottom: -1);
                    var label = new TextBlock { Text = text, Margin = V.Space(left: 7) };
                    label.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
                    sp.Children.Add(label);
                    AutomationProperties.SetName(b, text);
                }
                b.Content = sp;
            }
            else b.Content = text;
            b.Click += click;
            return b;
        }

        /// <summary>
        /// One rounded bar split into coloured parts with a legend under it - the same picture on Overview ("what is
        /// using the drive") and on Cleanup ("what the cleanable space is made of").
        /// </summary>
        public static void Composition(Grid bar, Panel legend, System.Collections.Generic.IList<(string Name, long Bytes, Brush Fill, Action Click)> parts)
        {
            bar.Children.Clear();
            bar.ColumnDefinitions.Clear();
            legend.Children.Clear();
            long total = 0;
            foreach (var p in parts) total += p.Bytes;
            if (total <= 0) return;
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.004, p.Bytes / (double)total), GridUnitType.Star) });
                var seg = new Border
                {
                    Background = p.Fill,
                    Margin = new Thickness(i == 0 ? 0 : 1, 0, 0, 0),
                    ToolTip = $"{p.Name}: {Format.Bytes(p.Bytes)} ({Format.Percent(p.Bytes / (double)total)})",
                    Cursor = p.Click != null ? System.Windows.Input.Cursors.Hand : null,
                };
                if (i == 0 || i == parts.Count - 1)
                    seg.SetResourceReference(Border.CornerRadiusProperty, parts.Count == 1 ? "Radius9" : i == 0 ? "BarStartCorners" : "BarEndCorners");
                var click = p.Click;
                if (click != null) OnClick(seg, click);
                Grid.SetColumn(seg, i);
                bar.Children.Add(seg);

                var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = V.Space(right: 18, bottom: 6), Background = Brushes.Transparent };
                item.Children.Add(new LayoutBorder(3) { Width = 9, Height = 9, Background = p.Fill, VerticalAlignment = VerticalAlignment.Center });
                item.Children.Add(new TextBlock { Text = p.Name, Margin = V.Space(left: 7), FontSize = 12.5, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis });
                item.Children.Add(new TextBlock { Text = Format.Bytes(p.Bytes), Style = StyleOf("Caption"), Margin = V.Space(left: 6), VerticalAlignment = VerticalAlignment.Center });
                if (click != null)
                {
                    item.Cursor = System.Windows.Input.Cursors.Hand;
                    OnClick(item, click);
                }
                legend.Children.Add(item);
            }
        }

        /// <summary>A click on a part that is no button: pressed and let go on it.  A press somewhere else that is let go over it is none.</summary>
        public static void OnClick(UIElement part, Action click)
        {
            bool pressed = false;
            part.MouseLeftButtonDown += (s, e) => pressed = true;
            part.MouseLeave += (s, e) => pressed = false;
            part.MouseLeftButtonUp += (s, e) =>
            {
                if (!pressed || e.Handled) return;
                pressed = false;
                e.Handled = true;
                click();
            };
        }

        /// <summary>Shown by views that need scan data.</summary>
        public static FrameworkElement NeedScan(MainWindow main, string icon, string title, string text, string view)
        {
            var sp = Nothing(icon, title, text);
            var b = Button(Words.Get("Choose locations"), (o, e) => main.ChooseLocations(view, null), "Primary");
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = V.Space(top: 18), Children = { b } };
            if (view == "explore")
            {
                var pc = Button(Words.Get("Scan This PC"), (o, e) => main.OpenThisPc(), null, "IcDrive");
                pc.Margin = V.Space(left: 8);
                buttons.Children.Add(pc);
            }
            sp.Children.Add(buttons);
            return sp;
        }

        /// <summary>What stands in an empty list: a sign, a heading and, where it helps, a line on what will be there.</summary>
        internal static Controls.EmptyState Nothing(string icon, string title, string text = null)
        {
            var sp = new Controls.EmptyState();
            var sign = new ContentControl { Style = StyleOf("EmptySign") };
            sign.SetResourceReference(FrameworkElement.TagProperty, icon);
            sp.Children.Add(sign);
            sp.Children.Add(Text(title, "EmptyTitle"));
            if (text != null) sp.Children.Add(Text(text, "EmptyText"));
            return sp;
        }

#if TESTS
        /// <summary>Screenshots: every fold open (--folds-open), to see what is under them.</summary>
        internal static bool OpenAllFolds;
#endif

        // folds opened while the app runs (pages are built again on a theme switch and after some changes)
        static readonly System.Collections.Generic.Dictionary<string, bool> _folds = new System.Collections.Generic.Dictionary<string, bool>();

        /// <summary>
        /// Options most people leave alone, folded under a quiet link - the same everywhere: a chevron and "3 more
        /// settings" (or "More name options"); a click shows them in place below it, and the link then folds them again.
        /// <paramref name="key"/> keeps it open while the app runs.  A fold with something changed inside starts open
        /// (<paramref name="startOpen"/>), so nothing that was set is ever out of sight.
        /// </summary>
        public static FrameworkElement Fold(string key, string more, string fewer, bool startOpen, FrameworkElement content, double indent = 0)
        {
            bool open = startOpen || (_folds.TryGetValue(key, out bool was) && was);
#if TESTS
            if (OpenAllFolds) open = true;
#endif
            var panel = new StackPanel();
            var chevron = Icon(open ? "IcChevronDown" : "IcChevronRight", 10, Res("Text2"));
            var label = new TextBlock { Text = open ? fewer : more, Margin = V.Space(left: 7), Foreground = Res("Text"), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            var link = new Button
            {
                Style = StyleOf("LinkButton"),
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { chevron, label } },
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(indent, 10, 0, 10),
            };
            content.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            link.Click += (s, e) =>
            {
                open = !open;
                _folds[key] = open;
                content.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                chevron.Data = Visuals.Icon(open ? "IcChevronDown" : "IcChevronRight");
                label.Text = open ? fewer : more;
            };
            panel.Children.Add(link);
            panel.Children.Add(content);
            return panel;
        }

        /// <summary>An active filter, as a chip: what it keeps, and an x that takes it off.</summary>
        public static Border FilterChip(string text, Action remove, string details = null, Controls.Picker from = null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var words = new TextBlock { Text = text, MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = details ?? text, VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(8, 0, 8, 1),
                FontSize = 12.5, Foreground = Res("OnPick") };
            row.Children.Add(from == null ? (UIElement)words : ChipChoices(words, from));
            row.Children.Add(new Border { Width = 1, Background = Res("PickEdge"), Opacity = 0.55 });
            var x = new Button
            {
                Style = StyleOf("IconButton"),
                Width = 22,
                Height = 22,
                Padding = new Thickness(6),
                ToolTip = Words.Get("Remove this filter"),
                Content = Icon("IcClose", 8, Res("OnPick")),
            };
            System.Windows.Automation.AutomationProperties.SetName(x, string.Format(Words.Get("Remove {0} filter"), text));
            x.Click += (s, e) => remove();
            row.Children.Add(x);
            return new LayoutBorder(6)
            {
                Background = Res("PickBar"),
                BorderBrush = Res("PickEdge"),
                BorderThickness = new Thickness(1),
                Margin = V.Space(0, 2, 6, 3),
                Child = row,
            };
        }

        /// <summary>The words of a chip as a button: what it filters by, what is chosen, and a click offers the other choices.</summary>
        static Button ChipChoices(TextBlock chosen, Controls.Picker from)
        {
            chosen.FontWeight = FontWeights.SemiBold;
            chosen.Margin = Space(left: 5, bottom: 1);
            var what = new TextBlock { Text = from.Caption, FontSize = 12.5, Foreground = Res("OnPick"), Opacity = 0.8, VerticalAlignment = VerticalAlignment.Center, Margin = Space(bottom: 1) };
            var choose = new Button
            {
                Style = StyleOf("IconButton"), Width = double.NaN, Height = 22, Padding = Space(8, 0, 8), ClickMode = ClickMode.Press, ToolTip = chosen.ToolTip,
                Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { what, chosen, new Path { Style = StyleOf("DropdownChevron"), Fill = Res("OnPick") } } },
            };
            System.Windows.Automation.AutomationProperties.SetName(choose, from.Caption + " " + chosen.Text);
            choose.Click += (s, e) => ButtonMenu.Toggle(choose, () =>
            {
                var menu = new ContextMenu();
                from.AddTo(menu.Items);
                return menu;
            });
            return choose;
        }

        /// <summary>
        /// A segmented choice - the filters and options of every page look like this: one rounded strip, the chosen
        /// segment raised.  <paramref name="set"/> runs when the user picks another one.
        /// </summary>
        public static Border Segments<T>(string group, T current, Action<T> set, params (string Label, T Value)[] options)
        {
            var host = new Border { Style = StyleOf("SegmentHost"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Style = StyleOf("SegmentRow") };
            foreach (var o in options)
            {
                // a value that is not one of the offered choices (edited by hand) simply shows nothing selected
                var rb = new RadioButton { Style = StyleOf("Segment"), GroupName = group, Content = o.Label, IsChecked = Equals(o.Value, current) };
                var value = o.Value;
                rb.Checked += (s, e) => set(value);
                sp.Children.Add(rb);
            }
            host.Child = sp;
            return host;
        }

#if TESTS
        /// <summary>Keeps what a check looks at as a picture, where SPACETIDE_PICTURES names a folder for them.</summary>
        internal static void KeepPicture(object content, string name)
        {
            if (Environment.GetEnvironmentVariable("SPACETIDE_PICTURES") is not string folder || content is not FrameworkElement shown) return;
            var view = new System.Windows.Media.Imaging.RenderTargetBitmap((int)shown.ActualWidth, (int)shown.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            view.Render(shown);
            using var file = System.IO.File.Create(System.IO.Path.Combine(folder, name + ".png"));
            new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(view) } }.Save(file);
        }
#endif

        /// <summary>Choices side by side, or where they have no room a menu of them that says which one is chosen.</summary>
        internal static Controls.OverflowGroup Folding(Panel choices, UIElement row)
        {
            var group = new Controls.OverflowGroup { HorizontalAlignment = HorizontalAlignment.Left, Items = { row } };
            var options = choices.Children;
            void Say() => group.Label = options.OfType<RadioButton>().FirstOrDefault(o => o.IsChecked == true)?.Content as string;
            choices.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((s, e) => Say()));
            group.Loaded += (s, e) => Say();
            group.FillMenu = items =>
            {
                foreach (RadioButton option in options)
                    new PageMenu(items).Choice((string)option.Content, option.IsChecked == true, () => option.IsChecked = true);
            };
            return group;
        }

    }
}
