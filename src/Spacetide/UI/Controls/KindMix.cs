using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// What a folder is made of: the kinds of files in it with the most space, by name and share, over a bar with a part for each kind.
    /// In the colors the charts have for them.
    /// </summary>
    internal sealed class KindMix : FrameworkElement
    {
        internal const double Least = 190, Most = 460;
        const double Dot = 8, DotGap = 6, Apart = 16, Bar = 5;

        (FileCategory Kind, long Bytes)[] _parts;
        long _all;
        bool _any;
        readonly KindSums _sums = new KindSums();

        internal KindMix() => FlowDirection = FlowDirection.LeftToRight;     // (it turns its parts itself, so that the letters stay as they are)

        /// <summary>What it shows has changed.</summary>
        internal event Action Changed;

        internal bool Any => _any;

        internal ChartAppearance TypeColors;
        Brush Ink(FileCategory kind) => TypeColors == null ? Visuals.CategoryBrush(kind) : Theme.Solid(TypeColors.TypeColour(kind));

        /// <summary>All of it in words, for a tip.</summary>
        internal string Whole => _parts == null ? "" : string.Join("\n", _parts.Select(part => Named(part) + ", " + Format.Bytes(part.Bytes)));

        internal void Clear()
        {
            _sums.Drop();
            (_any, _parts) = (false, null);
            Visibility = Visibility.Collapsed;
        }

        internal void Show(FileTree tree, IReadOnlyList<int> nodes)
        {
            long items = 0;
            bool folder = false;
            foreach (int node in nodes)
            {
                folder |= tree.IsDir(node);
                items += tree.IsDir(node) ? tree.Files[node] + tree.Dirs[node] : 1;
            }
            if (!folder && nodes.Count == 1 || items == 0 || tree.LiveSession != null) { Clear(); return; }     // (a scan still running changes under the walk)
            Visibility = Visibility.Visible;
            _any = true;
            _parts = null;
            if (_sums.Of(tree, nodes, sums => { Take(sums); Changed?.Invoke(); }) is { } known) Take(known);
            else InvalidateVisual();
        }

        // Search has already counted the bytes by kind, including files in matching folders.
        internal void Show(long[] sums)
        {
            _sums.Drop();
            Take(sums);
            _any = _all > 0;
            Visibility = _any ? Visibility.Visible : Visibility.Collapsed;
        }

        void Take(long[] sums)
        {
            _all = sums.Sum();
            _parts = sums.Select((bytes, kind) => ((FileCategory)kind, bytes)).Where(part => part.bytes > 0).OrderByDescending(part => part.bytes).ToArray();
            InvalidateVisual();
        }

        string Named((FileCategory Kind, long Bytes) part) => Words.Get(FileTypes.ShortName(part.Kind)) + " " + Format.Percent(part.Bytes / (double)_all);

        protected override Size MeasureOverride(Size room) => new Size(double.IsInfinity(room.Width) ? Most : Math.Min(Most, room.Width), 0);

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth, y = Math.Round(ActualHeight * 0.75) - 2;
            if (_parts == null || _all == 0 || width <= 0)
            {
                if (width > 0) LayoutMetrics.DrawBox(dc, Theme.Track, new Rect(0, y, width, Bar), 2);
                return;
            }
            Rect Part(double from, double top, double wide, double high) => new Rect(Reading.FromRight ? width - from - wide : from, top, wide, high);
            double size = System.Windows.Documents.TextElement.GetFontSize(this), scale = VisualTreeHelper.GetDpi(this).PixelsPerDip, x = 0;
            foreach (var part in _parts)
            {
                var text = Reading.Drawn(Named(part), Reading.Plain, size, Theme.Live("Text"), scale);
                if (x + Dot + DotGap + text.Width > width) break;
                LayoutMetrics.DrawBox(dc, Ink(part.Kind), Part(x, Math.Round((text.Height - Dot) / 2) + 1, Dot, Dot), 2);
                x += Dot + DotGap;
                dc.Write(text, Part(x, 0, text.Width, 0).TopLeft);
                x += Math.Ceiling(text.Width) + Apart;
            }
            // A kind too small for two pixels has no part of its own: the last one there is takes the rest.
            double at = 0, sum = 0;
            for (int i = 0; i < _parts.Length && at < width; i++)
            {
                sum += _parts[i].Bytes;
                bool last = i + 1 == _parts.Length || _parts[i + 1].Bytes * width / _all < 3;
                double to = last ? width : Math.Round(sum / _all * width);
                LayoutMetrics.DrawBox(dc, Ink(_parts[i].Kind), Part(at, y, Math.Max(1, to - at - (last ? 0 : 1)), Bar), last && i == 0 ? 2 : 0);
                if (last) break;
                at = to;
            }
        }
    }
}
