using System;
using System.Windows;
using System.Windows.Media;

namespace Spacetide.UI.Controls
{
    /// <summary>The sign of a drive that says how full it is: a small tank with that much in it.</summary>
    public sealed class Tank : FrameworkElement
    {
        double? _share;
        bool _lit;

        public Tank()
        {
            Width = 17;
            Height = 16;
            VerticalAlignment = VerticalAlignment.Center;
            IsHitTestVisible = false;
        }

        /// <summary>How much of the drive is used, 0 to 1; null while that is not known.</summary>
        internal double? Share { set { if (_share == value) return; _share = value; InvalidateVisual(); } }

        /// <summary>On the plate of a button whose menu is open: all in the ink of its words.</summary>
        internal bool Lit { set { if (_lit == value) return; _lit = value; InvalidateVisual(); } }

        protected override void OnRender(DrawingContext dc)
        {
            const double edge = 1.5;
            double radius = Math.Min(4, Theme.Look.Corner);
            var tank = new Rect(edge / 2, edge / 2, ActualWidth - edge, ActualHeight - edge);
            if (_share is double share)
            {
                var room = Rect.Inflate(tank, -edge, -edge);
                double height = Math.Max(1, Math.Round(room.Height * Math.Max(0, Math.Min(1, share))));
                dc.PushClip(new RectangleGeometry(room, Math.Max(0, radius - 1.5), Math.Max(0, radius - 1.5)));
                dc.DrawRectangle(Theme.Live(_lit ? "OnPick" : "Accent"), null, new Rect(room.X, room.Bottom - height, room.Width, height));
                dc.Pop();
            }
            dc.DrawRoundedRectangle(null, new Pen(Theme.Live(_lit ? "OnPick" : "Text2"), edge), tank, radius, radius);
        }
    }
}
