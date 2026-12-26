using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The files of two compared folders by size: those of one folder as areas, or of both as one bar.  What is the same in both has
    /// the colour of its kind, held back so that the rest stands out: what changed is amber, what only one of them has is grey.
    /// </summary>
    internal sealed class MatchPicture : FrameworkElement
    {
        /// <summary>So many of the largest files have an area of their own; the others share so many, as they would be too small to see.</summary>
        const int Largest = 200, Shared = 300;
        const double Gap = 1, SameLargest = 0.62, SameSmallest = 0.34;

        internal enum Shape { Left, Right, Bar }

        struct Tile
        {
            internal Rect Box;
            internal long Bytes;
            internal int Line, Files;   // the line it stands for; -1 for the smaller files together
            internal SameOrNot State;
            internal double Strength;
        }

        readonly Shape _shape;
        FileTree _tree;
        FolderMatch _match;
        Tile[] _tiles = Array.Empty<Tile>();
        int _pointed = -1;

        internal MatchPicture(Shape shape)
        {
            _shape = shape;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
        }

        /// <summary>The file pointed at in words; null when none is.</summary>
        internal event Action<string> Pointed;
        /// <summary>The line of a file that was clicked.</summary>
        internal event Action<int> Picked;

        // The charts' own colours, which are the same on light and dark.  Where the kind has the amber or the grey itself, violet stands for it.
        internal static Brush Ink(SameOrNot state, FileCategory kind) => Visuals.CategoryBrush(state switch
        {
            SameOrNot.Same => kind == FileCategory.Code || kind == FileCategory.System || kind == FileCategory.Other ? FileCategory.Archives : kind,
            SameOrNot.Changed => FileCategory.Code,
            _ => FileCategory.System,
        });

        /// <summary>What the colours mean.</summary>
        internal static IEnumerable<(Brush Color, string Name)> Colors(FileCategory kind)
        {
            var same = Ink(SameOrNot.Same, kind).Clone();
            same.Opacity = SameLargest;
            return new[] { (same, Words.Get("Same")), (Ink(SameOrNot.Changed, kind), Words.Get("Changed")), (Ink(SameOrNot.OnlyLeft, kind), Words.Get("Only in one")) };
        }

        /// <summary>The same in one row, for beside the bar.</summary>
        internal static StackPanel Legend(FileCategory kind)
        {
            var legend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var (color, name) in Colors(kind))
            {
                legend.Children.Add(new LayoutBorder("SwatchCorners") { Width = 10, Height = 10, Background = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 1, 6, 0) });
                var text = V.Text(name, size: 12, brush: V.Res("Text2"));
                text.VerticalAlignment = VerticalAlignment.Center;
                legend.Children.Add(text);
            }
            return legend;
        }

        internal void Show(FolderMatch match)
        {
            (_tree, _match, _pointed) = (match?.Tree, match, -1);
            _tiles = match == null || match.Lines == 0 ? Array.Empty<Tile>() : Tiles();
            Place();
            InvalidateVisual();
        }

        int FileOf(int line) => _shape == Shape.Left ? _match.LeftFile(line) : _shape == Shape.Right ? _match.RightFile(line)
            : _match.LeftFile(line) >= 0 ? _match.LeftFile(line) : _match.RightFile(line);

        // the largest first, in the bar by what they are before that
        Tile[] Tiles()
        {
            long Bytes(int line) => _shape == Shape.Bar ? _match.SizeOf(line) : _match.FileSize(FileOf(line));
            var lines = Enumerable.Range(0, _match.Lines).Where(line => FileOf(line) >= 0 && Bytes(line) > 0).ToArray();
            ParallelSort.Sort(lines, (a, b) => Bytes(b).CompareTo(Bytes(a)) is int c && c != 0 ? c : a.CompareTo(b));
            var tiles = lines.Take(Largest).Select(line => new Tile { Line = line, Files = 1, Bytes = Bytes(line), State = _match.State(line) }).ToList();
            int each = Math.Max(1, (lines.Length - Largest) / Shared);
            foreach (var rest in lines.Skip(Largest).GroupBy(_match.State))
                foreach (var some in rest.Select((line, i) => (line, i)).GroupBy(file => file.i / each, file => file.line))
                    tiles.Add(new Tile { Line = some.Count() == 1 ? some.First() : -1, Files = some.Count(), Bytes = some.Sum(Bytes), State = rest.Key });
            return (_shape == Shape.Bar ? tiles.OrderBy(t => Order(t.State)).ThenByDescending(t => t.Bytes) : tiles.OrderByDescending(t => t.Bytes)).ToArray();
        }

        static int Order(SameOrNot state) => state switch { SameOrNot.OnlyLeft => 0, SameOrNot.Changed => 1, SameOrNot.Same => 2, _ => 3 };

        void Place()
        {
            double width = ActualWidth, height = ActualHeight;
            if (_tiles.Length == 0 || width < 1 || height < 1) return;
            double all = _tiles.Sum(t => (double)t.Bytes);
            for (int i = 0; i < _tiles.Length; i++) _tiles[i].Strength = _tiles[i].State == SameOrNot.Same ? SameLargest - (SameLargest - SameSmallest) * i / _tiles.Length : 1;
            if (_shape != Shape.Bar)
            {
                var boxes = new Rect[_tiles.Length];
                TreemapChart.Squarify(_tiles.Select(t => t.Bytes / all * width * height).ToList(), new Rect(0, 0, width, height), boxes);
                for (int i = 0; i < boxes.Length; i++) _tiles[i].Box = boxes[i];
                return;
            }
            double x = 0;
            for (int i = 0; i < _tiles.Length; i++)
            {
                double wide = _tiles[i].Bytes / all * width;
                _tiles[i].Box = new Rect(x, 0, wide, height);
                x += wide;
            }
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            Place();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));   // (the gaps can be pointed at too)
            if (_match == null) return;
            double drawn = 0;
            for (int i = 0; i < _tiles.Length; i++)
            {
                var tile = _tiles[i];
                var box = tile.Box;
                // in the bar, files too narrow for an area of their own run into one
                double gap = _shape == Shape.Bar && box.Width < 3 && i + 1 < _tiles.Length && _tiles[i + 1].State == tile.State ? 0 : Gap;
                if (_shape == Shape.Bar && box.Right - drawn < 1 && i + 1 < _tiles.Length) continue;
                if (_shape == Shape.Bar) box = new Rect(drawn, 0, box.Right - drawn, box.Height);
                drawn = tile.Box.Right;
                box = new Rect(box.X, box.Y, Math.Max(0.5, box.Width - gap), Math.Max(0.5, box.Height - (_shape == Shape.Bar ? 0 : Gap)));
                dc.PushOpacity(tile.Strength);
                dc.DrawRectangle(Ink(tile.State, _match.Kind), null, box);
                dc.Pop();
                if (i == _pointed && box.Width > 3) dc.DrawRectangle(null, new Pen(V.Res("Text"), 2), new Rect(box.X + 1, box.Y + 1, box.Width - 2, Math.Max(0, box.Height - 2)));
            }
        }

        void Point(int tile)
        {
            if (tile == _pointed) return;
            _pointed = tile;
            InvalidateVisual();
            Pointed?.Invoke(tile < 0 ? null : Said(_tiles[tile]));
        }

        string Said(Tile tile) => (tile.Line < 0 ? string.Format(Words.Get("{0} smaller files"), tile.Files.ToString("N0")) : _tree.GetName(FileOf(tile.Line))) +
            "  " + Format.Bytes(tile.Bytes) + ", " + NameOf(tile.State);

        internal static string NameOf(SameOrNot state) => Words.Get(state switch
        {
            SameOrNot.Same => "Same",
            SameOrNot.Changed => "Changed",
            SameOrNot.OnlyLeft => Side("Only left", "Only right"),
            _ => Side("Only right", "Only left"),
        });

        /// <summary>The first of the two folders stands at the left, but at the right where the page is read from there.</summary>
        internal static string Side(string first, string fromRight) => Reading.FromRight ? fromRight : first;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var at = e.GetPosition(this);
            Point(Array.FindIndex(_tiles, tile => tile.Box.Contains(at)));
        }

        protected override void OnMouseLeave(MouseEventArgs e) => Point(-1);

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (Picked == null || _pointed < 0 || _tiles[_pointed].Line < 0) return;
            Picked(_tiles[_pointed].Line);
            e.Handled = true;
        }
    }
}
