using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace Spacetide.UI
{
    /// <summary>What shows on the program's icon that a scan runs: the ring in it turns by the clock, and a green dot is on the taskbar button.</summary>
    static class ScanSign
    {
        static readonly Color Ink = Color.FromRgb(0x3D, 0xD6, 0x7A), Under = Color.FromRgb(0x17, 0x4A, 0x80);
        /// <summary>The pictures of one turn of the ring.</summary>
        internal const int Steps = 12;
        static ImageSource _dot;

        /// <summary>For the button in the taskbar, which Windows lays over its corner itself.</summary>
        internal static ImageSource Dot
        {
            get
            {
                if (_dot != null) return _dot;
                var fill = new SolidColorBrush(Ink);
                fill.Freeze();
                var edge = new Pen(Brushes.Black, 1.5);
                edge.Freeze();
                var group = new DrawingGroup();
                group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
                group.Children.Add(new GeometryDrawing(fill, edge, new EllipseGeometry(new Point(8, 8), 5.5, 5.5)));
                var dot = new DrawingImage(group);
                dot.Freeze();
                return _dot = dot;
            }
        }

        /// <summary>A copy of an icon with the dot in its lower right corner, and a gap around it that shows what is behind. Zero when Windows
        /// does not hand out its picture.</summary>
        internal static IntPtr On(IntPtr icon) => With(icon, Draw);

        /// <summary>A copy of an icon whose ring is green and has turned so many <see cref="Steps"/>. Zero as with the dot.</summary>
        internal static IntPtr Turned(IntPtr icon, int step) => With(icon, (pixels, width, height) => Ring(pixels, width, height, step / (double)Steps));

        static unsafe IntPtr With(IntPtr icon, Action<uint[], int, int> draw)
        {
            if (icon == IntPtr.Zero || !GetIconInfo(icon, out var info)) return IntPtr.Zero;
            IntPtr dc = GetDC(IntPtr.Zero);
            try
            {
                if (info.Color == IntPtr.Zero || GetObject(info.Color, Marshal.SizeOf(typeof(BITMAP)), out var bitmap) == 0) return IntPtr.Zero;
                int width = bitmap.Width, height = bitmap.Height;
                if (width < 8 || height < 8 || width > 256 || height > 256) return IntPtr.Zero;
                var head = new BITMAPINFO { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
                var pixels = new uint[width * height];
                fixed (uint* data = pixels)
                {
                    if (GetDIBits(dc, info.Color, 0, (uint)height, data, ref head, 0) == 0) return IntPtr.Zero;
                    draw(pixels, width, height);
                    IntPtr color = CreateDIBSection(dc, ref head, 0, out uint* bits, IntPtr.Zero, 0);
                    if (color == IntPtr.Zero) return IntPtr.Zero;
                    try
                    {
                        for (int i = 0; i < pixels.Length; i++) bits[i] = data[i];
                        var made = new ICONINFO { IsIcon = 1, Mask = info.Mask, Color = color };
                        return CreateIconIndirect(ref made);
                    }
                    finally { DeleteObject(color); }
                }
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, dc);
                if (info.Color != IntPtr.Zero) DeleteObject(info.Color);
                if (info.Mask != IntPtr.Zero) DeleteObject(info.Mask);
            }
        }

        internal static void Draw(uint[] pixels, int width, int height)
        {
            double size = Math.Min(width, height), radius = size * 0.25, gap = Math.Max(1, size * 0.07), x0 = width - radius, y0 = height - radius;
            uint ink = (uint)(Ink.R << 16 | Ink.G << 8 | Ink.B);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    double from = Math.Sqrt((x + 0.5 - x0) * (x + 0.5 - x0) + (y + 0.5 - y0) * (y + 0.5 - y0));
                    double cleared = Math.Max(0, Math.Min(1, radius + gap + 0.5 - from)), filled = Math.Max(0, Math.Min(1, radius + 0.5 - from));
                    if (cleared == 0) continue;
                    ref uint pixel = ref pixels[y * width + x];
                    pixel = filled > 0 ? (uint)Math.Round(filled * 255) << 24 | ink : (uint)Math.Round((pixel >> 24) * (1 - cleared)) << 24 | pixel & 0xFFFFFF;
                }
        }

        /// <summary>The ring of the logo in green, bright at its head and fading behind it, on a dark one that covers the white.</summary>
        internal static void Ring(uint[] pixels, int width, int height, double turn)
        {
            const int Fine = 4;            // parts of a pixel, each way
            const double Long = 0.83;      // of the whole ring
            double size = Math.Min(width, height), radius = size * 0.385, half = Math.Max(2.2, size * 0.14) / 2;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    double under = 0, lit = 0;
                    for (int part = 0; part < Fine * Fine; part++)
                    {
                        double dx = x + (part % Fine + 0.5) / Fine - width / 2.0, dy = y + (part / Fine + 0.5) / Fine - height / 2.0;
                        double off = Math.Abs(Math.Sqrt(dx * dx + dy * dy) - radius);
                        if (off > half + 0.5) continue;
                        under++;
                        if (off > half) continue;
                        double behind = Math.Atan2(dx, -dy) / (2 * Math.PI) - turn;
                        behind -= Math.Floor(behind);
                        if (behind <= Long) lit += behind / Long;
                    }
                    if (under == 0) continue;
                    ref uint pixel = ref pixels[y * width + x];
                    pixel = Over(Over(pixel, Under, under / (Fine * Fine)), Ink, lit / (Fine * Fine));
                }
        }

        static uint Over(uint pixel, Color ink, double share)
        {
            double kept = (pixel >> 24) / 255.0 * (1 - share), alpha = share + kept;
            if (alpha <= 0) return 0;
            uint Mix(byte color, int shift) => (uint)Math.Round((color * share + (pixel >> shift & 0xFF) * kept) / alpha) << shift;
            return (uint)Math.Round(alpha * 255) << 24 | Mix(ink.R, 16) | Mix(ink.G, 8) | Mix(ink.B, 0);
        }

        [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);

        [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public int IsIcon, X, Y; public IntPtr Mask, Color; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int Type, Width, Height, WidthBytes; public ushort Planes, Bits; public IntPtr Data; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, XPerMeter, YPerMeter, Used, Important, Colors; }
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon, out ICONINFO info);
        [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref ICONINFO info);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int GetObject(IntPtr item, int size, out BITMAP bitmap);
        [DllImport("gdi32.dll")] static extern unsafe int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, uint* bits, ref BITMAPINFO info, uint usage);
        [DllImport("gdi32.dll")] static extern unsafe IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO info, uint usage, out uint* bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
    }
}
