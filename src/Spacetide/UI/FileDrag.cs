using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;
using Com = System.Runtime.InteropServices.ComTypes;

namespace Spacetide.UI
{
    /// <summary>
    /// Files and folders dragged out of a list, to File Explorer, to another program or to a folder in Explore, with their icon and
    /// name under the pointer.  Whoever takes them copies or moves them; what is gone afterwards leaves the lists (<see cref="MovedAway"/>).
    /// </summary>
    static class FileDrag
    {
        /// <summary>What is dragged out of this window at this moment, else null.</summary>
        internal static FilesData Own { get; private set; }

        /// <summary>The list or chart it is dragged from.</summary>
        internal static FrameworkElement From { get; private set; }

        /// <summary>A button of the mouse is held: what is dragged was not dropped yet.</summary>
        internal static bool Held => GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0;

        internal static DependencyObject Above(DependencyObject part) => part is Visual ? VisualTreeHelper.GetParent(part) : LogicalTreeHelper.GetParent(part);

        /// <summary>
        /// Meant as a drag: the button is still held, and the pointer far enough from where it went down.  Right after the press that is
        /// further, or a hand that slips in a quick click would drag a folder instead of opening it.
        /// </summary>
        /// <param name="held">For how many milliseconds.</param>
        internal static bool Begins(Vector way, int held, bool right = false)
        {
            int least = held < 400 ? 3 : 1;
            return (Math.Abs(way.X) >= least * SystemParameters.MinimumHorizontalDragDistance || Math.Abs(way.Y) >= least * SystemParameters.MinimumVerticalDragDistance) &&
                GetAsyncKeyState(GetSystemMetrics(23) != 0 != right ? 2 : 1) < 0;   // (the buttons may be swapped; what WPF says of them is as old as its last message)
        }

        /// <summary>Where the pointer was when the message now at work was sent; WPF says where it is by now.</summary>
        internal static Point Pointer(Visual within)
        {
            int at = GetMessagePos();
            return within.PointFromScreen(new Point((short)at, (short)(at >> 16)));
        }

        /// <summary>Whether the pointer is on the icon or the name of a row's item, by which it is dragged; beside them a drag picks rows,
        /// as in File Explorer.</summary>
        internal static bool OnItem(ListViewItem row, MouseEventArgs e)
        {
            if (OnButton(row, e) || IconOf(row) is not { } icon) return false;
            double x = e.GetPosition(row).X;
            var place = Place(icon, icon.RenderSize.Width, row);
            // (the name follows the icon in the same panel; where it has the room of the column, it ends with its letters)
            if (VisualTreeHelper.GetParent(icon) is Panel cell)
                foreach (var name in cell.Children.OfType<FrameworkElement>().SkipWhile(part => part != icon).Skip(1).Where(part => part.IsVisible).Take(1))
                    place.Union(Place(name, name.FlowDirection != row.FlowDirection ? name.RenderSize.Width
                        : Math.Min(name.RenderSize.Width, name.DesiredSize.Width - name.Margin.Left - name.Margin.Right), row));
            return x >= place.Left && x <= place.Right;
        }

        static Rect Place(FrameworkElement part, double width, ListViewItem row) =>
            part.TransformToAncestor(row).TransformBounds(new Rect(0, 0, Math.Max(0, width), part.RenderSize.Height));

        static ItemIcon IconOf(DependencyObject part)
        {
            for (int i = 0, count = VisualTreeHelper.GetChildrenCount(part); i < count; i++)
                if (VisualTreeHelper.GetChild(part, i) is var child && (child as ItemIcon ?? IconOf(child)) is { IsVisible: true } icon) return icon;
            return null;
        }

        static bool OnButton(ListViewItem row, MouseEventArgs e)
        {
            for (var hit = e.OriginalSource as DependencyObject; hit != null && hit != row; hit = Above(hit))
                if (hit is ButtonBase or Thumb) return true;
            return false;
        }

        /// <summary>Lets the rows of a list be dragged that is one of WPF's own; a <see cref="RangeList"/> does it itself.</summary>
        internal static void Attach(ListView list, Action drag)
        {
            Point? down = null;
            int since = 0;
            ListViewItem alone = null;   // picked alone when the button is let go: with the press, the others would be let go of
            list.PreviewMouseLeftButtonDown += (s, e) =>
            {
                (down, alone) = (null, null);
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || ListSelection.ItemAt(list, e) is not { } row) return;
                bool several = row.IsSelected && list.SelectedItems.Count > 1;
                if (OnButton(row, e) || !row.IsSelected && !OnItem(row, e)) return;
                (down, since) = (Pointer(list), e.Timestamp);
                if (!several || e.ClickCount > 1) return;
                alone = row;
                Mouse.Capture(list);
                row.Focus();
                e.Handled = true;
            };
            // (held by the list itself, so that WPF does not pick each row the pointer comes over before the drag begins)
            list.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) =>
            {
                if (down == null) return;
                Mouse.Capture(null);   // (WPF's list took it for itself and its rows)
                Mouse.Capture(list);
            }), handledEventsToo: true);
            list.PreviewMouseLeftButtonUp += (s, e) =>
            {
                var (held, only) = (down != null, alone);
                (down, alone) = (null, null);   // (letting go of the mouse tells of a move)
                if (held && list.IsMouseCaptured) list.ReleaseMouseCapture();
                if (only is { IsSelected: true } row)
                    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) row.IsSelected = false;
                    else
                    {
                        object item = row.Content;
                        list.SelectedItems.Clear();
                        list.SelectedItem = item;
                    }
            };
            list.PreviewMouseMove += (s, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed) (down, alone) = (null, null);
                if (down is not { } from) return;
                e.Handled = true;
                if (!Begins(e.GetPosition(list) - from, unchecked(e.Timestamp - since))) return;
                (down, alone) = (null, null);
                drag();
            };
        }

        /// <param name="paths">Asked for when the first program wants to know them.</param>
        /// <param name="movable">False for what is to stay where it is: it can only be copied.</param>
        /// <param name="zipped">What they are in a ZIP file: they are unpacked for the program that takes them.</param>
        internal static void Start(FrameworkElement from, Func<IEnumerable<string>> paths, string name, ItemSymbol icon, bool movable, string[] zipped = null)
        {
            if (Own != null) return;
            using var files = Own = new FilesData(paths) { Zipped = zipped };
            From = from;
            try
            {
                Mouse.Capture(null);
                Show(files, Picture(from, name, icon), VisualTreeHelper.GetDpi(from));
#if TESTS
                if (Dragged != null) { Dragged(files, movable); return; }
                if (Cli.Walk.Alone) return;
#endif
                // (Windows' own source of a drag: it shows the picture with the pointer, and what the window under it says it would do)
                const int canceled = 0x40101;
                using (AdminDrop.Within(from))
                    if (SHDoDragDrop(((HwndSource)PresentationSource.FromVisual(from)).Handle, files, IntPtr.Zero,
                        (int)(DragDropEffects.Copy | DragDropEffects.Link | (movable ? DragDropEffects.Move : 0)), out int done) == canceled) return;
                    else if (done != 0) files.Unpack();     // (a program that asked for the list before they were dropped)
            }
            finally
            {
                Own = null;
                From = null;
            }
            // (File Explorer moves by itself and may say that nothing was done)
            if (movable && Window.GetWindow(from) is MainWindow main) MovedAway.Expect(main, files.Paths);
        }
#if TESTS
        /// <summary>For the checks: what would be dragged, without a drag, which needs a pointer.</summary>
        internal static Action<FilesData, bool> Dragged;
#endif

        /// <summary>Rows of a page's own list, told by their paths: to be copied, as the page still has them on its list.</summary>
        internal static void Start(FrameworkElement from, IList<string> paths, int folders)
        {
            if (paths.Count == 0) return;
            Start(from, () => paths, paths.Count == 1 ? FileTree.NameIn(paths[0]) : ToolList.Items(paths.Count, folders),
                paths.Count == 1 ? ItemSymbol.ForPath(paths[0], folders == 1) : ItemSymbol.Sign("IcFiles", "Text2"), movable: false);
        }

        /// <summary>The items of a scan, as rows of a list or of a chart's own.</summary>
        internal static void Start(FrameworkElement from, FileTree t, IList<int> nodes)
        {
            if (t == null || nodes == null || nodes.Count == 0 || nodes.Any(n => !t.IsAlive(n) || t.Has(n, NodeFlags.Virtual | NodeFlags.Metadata) || t.IsSet && n == t.Root)) return;
            var icon = nodes.Count == 1 ? ItemSymbol.ForPath(t.GetPath(nodes[0]), t.IsDir(nodes[0])) : ItemSymbol.Sign("IcFiles", "Text2");
            Start(from, () => nodes.Select(t.GetPath), nodes.Count == 1 ? t.GetName(nodes[0]) : ToolList.Items(nodes.Count, nodes.Count(t.IsDir)), icon,
                nodes.All(n => Safety.CanDelete(t, n, out _)));
        }

        // ------------------------------------------------------------------ the picture under the pointer

        internal static BitmapSource Picture(FrameworkElement from, string name, ItemSymbol icon)
        {
            var text = V.Text(name);
            text.MaxWidth = 260;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            text.FlowDirection = FlowDirection.LeftToRight;
            text.VerticalAlignment = VerticalAlignment.Center;
            var card = new Border
            {
                Background = V.Res("Elevated"), BorderBrush = V.Res("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = V.Space(8, 5, 10, 5), Opacity = 0.94,
                SnapsToDevicePixels = true, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { new ItemIcon { Symbol = icon, Margin = V.Space(right: 6) }, text } }
            };
            Letters(card, from);
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            card.Arrange(new Rect(card.DesiredSize));
            card.UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(from);
            var picture = new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(card.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            picture.Render(card);
            return picture;
        }

        // (in no window, it has no letters of its own)
        static void Letters(Border card, FrameworkElement from)
        {
            System.Windows.Documents.TextElement.SetFontFamily(card, System.Windows.Documents.TextElement.GetFontFamily(from));
            System.Windows.Documents.TextElement.SetFontSize(card, 13);
            System.Windows.Documents.TextElement.SetForeground(card, V.Res("Text"));
        }

        /// <summary>Gives Windows the picture, which it shows with the pointer over every program that knows how; without one the pointer is alone.</summary>
        internal static bool Show(FilesData files, BitmapSource picture, DpiScale dpi)
        {
            int width = picture.PixelWidth, height = picture.PixelHeight;
            var header = new BitmapHeader { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
            IntPtr bitmap = CreateDIBSection(IntPtr.Zero, ref header, 0, out IntPtr pixels, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero) return false;
            try
            {
                picture.CopyPixels(new Int32Rect(0, 0, width, height), pixels, width * height * 4, width * 4);
                // (beside the pointer, so that the folder it is over stays in sight)
                var image = new DragImage { Width = width, Height = height, X = -(int)(14 * dpi.DpiScaleX), Y = -(int)(8 * dpi.DpiScaleY), Bitmap = bitmap, NoColor = -1 };
                if (((IDragSourceHelper)new DragDropHelper()).InitializeFromBitmap(ref image, files) != 0) return false;
                bitmap = IntPtr.Zero;   // (Windows' now)
                return true;
            }
            catch (Exception ex) when (ex is COMException || ex is InvalidCastException) { return false; }
            finally { if (bitmap != IntPtr.Zero) DeleteObject(bitmap); }
        }

        [ComImport, Guid("4657278A-411B-11D2-839A-00C04FD918D0")] internal class DragDropHelper { }

        [ComImport, Guid("DE5BF786-477A-11D2-839D-00C04FD918D0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDragSourceHelper
        {
            [PreserveSig] int InitializeFromBitmap(ref DragImage image, Com.IDataObject data);
            [PreserveSig] int InitializeFromWindow(IntPtr window, IntPtr at, Com.IDataObject data);
        }

        [StructLayout(LayoutKind.Sequential)] struct DragImage { public int Width, Height, X, Y; public IntPtr Bitmap; public int NoColor; }
        [StructLayout(LayoutKind.Sequential)] struct BitmapHeader { public int Size, Width, Height; public short Planes, Bits; public int Compression, Bytes, PerX, PerY, Used, Important; }
        [DllImport("shell32.dll")] static extern int SHDoDragDrop(IntPtr window, Com.IDataObject data, IntPtr source, int effects, out int done);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader header, uint colors, out IntPtr pixels, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
        [DllImport("user32.dll")] static extern int GetMessagePos();
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int which);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    }
}
