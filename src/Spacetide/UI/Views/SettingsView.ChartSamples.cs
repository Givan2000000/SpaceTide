using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Cleanup;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Recover;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The chart that is being customized, as its page draws it, with things made up for it.
    public sealed partial class SettingsView
    {
        /// <summary>The chart being edited, beside its settings.</summary>
        ChartPreview _besideChart;

        FrameworkElement ShowChart(bool small)
        {
            var kind = _shownEditor;
            string name = PageCharts.On(PageCharts.PageOf(kind)).Length > 1 ? PageCharts.NameOf(kind) : PageCharts.NameOfPage(PageCharts.PageOf(kind));
            if (PageCharts.ShapeOf(kind) is { } shape) return Scenes(small, Scene(name, RecordSample(small, shape: shape)));
            if (PageCharts.Of(kind) is { Map: false })
                return Scenes(small, Scene(name, kind switch
                {
                    PageCharts.Names => NamesSample(small),
                    PageCharts.Route => CopySample(small),
                    PageCharts.Cleanup => CleanupSample(small),
                    PageCharts.Recovered => RecoverSample(small),
                    PageCharts.Speeds => SpeedSample(small),
                    _ => CompareSample(small),
                }));
            _besideChart = new ChartPreview(kind) { Height = small ? double.NaN : 360 };
            var scene = Scene(name, _besideChart);
            if (small || kind < 0) return scene;
            var about = V.Text(Charts.Of(kind).About, "Caption");
            about.TextWrapping = TextWrapping.Wrap;
            return new StackPanel { Children = { scene, about } };
        }

        /// <summary>The names of a few files as they are and as they will be: what a pattern found in them, and what is new.</summary>
        static FrameworkElement NamesSample(bool small)
        {
            NamePart Part(string text, int group = 0, bool changed = false) => new NamePart { Text = text, Mark = group == 0 ? 0 : group + 1, Changed = changed };
            var names = new[] { ("2026", "07", "14", "Harbor"), ("2026", "07", "15", "Market"), ("2026", "08", "02", "Lake"), ("2026", "08", "09", "Old town"), ("2026", "09", "21", "Bridge") };
            var grid = new Grid { Margin = V.Space(14, 8, 14, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            void Cell(FrameworkElement part, int column)
            {
                part.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetRow(part, grid.RowDefinitions.Count - 1);
                Grid.SetColumn(part, column);
                grid.Children.Add(part);
            }
            void Line(params FrameworkElement[] cells)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(27) });
                for (int i = 0; i < cells.Length; i++) Cell(cells[i], i);
            }
            Line(V.Text(Words.Get("Name"), "Caption"), V.Text(Words.Get("New name"), "Caption"));
            foreach (var (year, month, day, place) in names.Take(small ? 3 : 5))
            {
                var before = V.Text("");
                DiffText.SetLine(before, new NameLine { Old = true, Ink = "Text", Parts = new[] { Part(year, 1), Part("-"), Part(month, 2), Part("-"), Part(day, 3), Part("_", changed: true), Part(place, 4), Part(".jpg") } });
                var after = V.Text("");
                DiffText.SetLine(after, new NameLine { Ink = "Text", Parts = new[] { Part(place, 4), Part(", trip ", changed: true), Part(day, 3), Part(".", changed: true), Part(month, 2), Part(".", changed: true), Part(year, 1), Part(".jpg") } });
                Line(before, after);
            }
            return grid;
        }

        /// <summary>Folders on their way to another drive, and how fast that goes.</summary>
        static FrameworkElement CopySample(bool small)
        {
            RoutePicture.Box Box(string name, FileCategory kind, long gigabytes) => new RoutePicture.Box { Name = Words.Get(name), Note = Format.Bytes(gigabytes << 30), Bytes = gigabytes << 30, Kind = kind };
            var boxes = new[] { Box("Videos", FileCategory.Video, 62), Box("Pictures", FileCategory.Images, 38), Box("Music", FileCategory.Audio, 27), Box("Documents", FileCategory.Documents, 20) };
            if (small) boxes = boxes.Take(2).ToArray();
            var route = new RoutePicture
            {
                From = "C:", To = "D:", Left = boxes, Added = boxes.Sum(box => box.Bytes),
                Drive = new VolumeInfo { Root = @"D:\", Letter = 'D', Label = Words.Get("Data"), TotalBytes = 512L << 30, FreeBytes = 320L << 30 }, Height = small ? 150 : 290, Margin = V.Space(12, 4, 12, 8),
            };
            var speed = new SpeedStrip { Height = small ? 34 : 60, Margin = V.Space(12, 0, 12, 12) };
            for (int i = 0; i <= 62; i++) speed.Add(i / 100.0, 5.2e8 + 1.1e8 * Math.Sin(i / 4.0) + 6e7 * Math.Sin(i * 1.7) - (i is > 28 and < 34 ? 2.4e8 : 0));
            return new StackPanel { Children = { route, speed } };
        }

        /// <summary>What Cleanup found, a box for each, as many as there are colors.</summary>
        static FrameworkElement CleanupSample(bool small)
        {
            string[] names = { "Temporary files (Windows)", "Windows Update download cache", "Thumbnail cache", "Recycle Bin", "Error reports", "Browser cache", "Shader cache", "Log files" };
            int[] sizes = { 5230, 3940, 2610, 1870, 1240, 960, 710, 540 };
            var rows = names.Take(Theme.Boxes.Length).Select((name, i) => new CleanRow(new CleanupItem { Title = name, Bytes = (long)sizes[i] << 20, Files = 1 }) { Hue = i }).ToArray();
            var map = new CleanMap { Height = small ? 190 : 300, Margin = V.Space(8, 8, 7, 7) };
            map.Show(rows, false, _ => true);
            foreach (var row in rows) row.Lit = true;
            return map;
        }

        /// <summary>A damaged file as it is checked, and one that is being restored in the pieces it lay in.</summary>
        static FrameworkElement RecoverSample(bool small)
        {
            const long bytes = 640L << 20;
            var lost = new[] { new Recovery.DamageRange(bytes * 31 / 100, bytes * 38 / 100, true), new Recovery.DamageRange(bytes * 71 / 100, bytes * 76 / 100, true) };
            var squares = new SquareMap { Height = small ? 84 : 186, Margin = V.Space(14, 12, 14, 10) };
            squares.ShowDamage(bytes, lost, Theme.Live("RecoverIntact"));
            var pieces = new PartsBar { Height = 9, Margin = V.Space(14, 0, 14, 10) };
            pieces.Show(new[] { 5L, 3, 6, 2, 4 }, new[] { 13L, 14 });
            pieces.Fill(0.55);
            return new StackPanel { Children = { squares, pieces, KeyOf(PageCharts.Recovered, "RecoverIntact", "RecoverLost", "RecoverDone") } };
        }

        /// <summary>What the parts of a picture stand for, in the theme's brushes of these names.</summary>
        static FrameworkElement KeyOf(ChartKind kind, params string[] inks)
        {
            var key = new WrapPanel { Margin = V.Space(14, 0, 0, 10) };
            for (int i = 0; i < inks.Length; i++)
            {
                var words = V.Text(PageCharts.Of(kind).PartName(ChartColoring.Change, i), brush: V.Res("Text2"));
                words.VerticalAlignment = VerticalAlignment.Center;
                key.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = V.Space(right: 16), Children =
                {
                    new Border { Width = 11, Height = 11, Background = Theme.Live(inks[i]), VerticalAlignment = VerticalAlignment.Center, Margin = V.Space(right: 6) }, words,
                } });
            }
            return key;
        }

        /// <summary>The speeds of a drive, reading and writing.</summary>
        static FrameworkElement SpeedSample(bool small)
        {
            var grid = new Grid { Margin = V.Space(12, 12, 12, 12) };
            foreach (var width in new[] { new GridLength(1, GridUnitType.Star), new GridLength(SpeedCell.Gap), new GridLength(1, GridUnitType.Star) }) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            var lines = new[] { (0.96, 0.84, "7,120 MB/s", "6,240 MB/s"), (0.62, 0.55, "4,600 MB/s", "4,080 MB/s"), (0.31, 0.38, "2,300 MB/s", "2,820 MB/s"), (0.09, 0.17, "670 MB/s", "1,260 MB/s") };
            for (int i = 0; i < (small ? 2 : lines.Length); i++)
            {
                var (read, write, reads, writes) = lines[i];
                foreach (bool writing in new[] { false, true })
                {
                    string head = Words.Get(writing ? "Write" : "Read"), says = writing ? writes : reads;
                    var cell = new SpeedCell(head + ": " + says, writing, writing ? write : read, says, true, i == 0 ? head : null, null) { Margin = new Thickness(0, 0, 0, SpeedCell.Gap) };
                    Grid.SetRow(cell, i);
                    Grid.SetColumn(cell, writing ? 2 : 0);
                    grid.Children.Add(cell);
                }
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }
            return grid;
        }

        /// <summary>Two folders beside each other by their files, and both as one bar.</summary>
        static FrameworkElement CompareSample(bool small)
        {
            MatchPicture.Tile Tile(SameOrNot state, long megabytes) => new MatchPicture.Tile { State = state, Bytes = megabytes << 20, Files = 1, Line = -1 };
            var same = new[] { 420L, 300, 240, 180, 150, 120, 90, 60, 40 }.Select(size => Tile(SameOrNot.Same, size)).ToArray();
            var changed = new[] { 260L, 110, 70 }.Select(size => Tile(SameOrNot.Changed, size)).ToArray();
            var left = new[] { 330L, 130 }.Select(size => Tile(SameOrNot.OnlyLeft, size)).ToArray();
            var right = new[] { 210L, 90, 50 }.Select(size => Tile(SameOrNot.OnlyRight, size)).ToArray();
            MatchPicture Picture(MatchPicture.Shape shape, double height, params MatchPicture.Tile[][] parts)
            {
                var picture = new MatchPicture(shape) { Height = height };
                picture.ShowSample(parts.SelectMany(part => part).ToArray(), FileCategory.Images);
                return picture;
            }
            var bar = Picture(MatchPicture.Shape.Bar, 22, left, changed, same, right);
            bar.Margin = V.Space(12, 12, 12, 10);
            var folders = new Grid { Margin = V.Space(12, 0, 12, 10) };
            foreach (var width in new[] { new GridLength(1, GridUnitType.Star), new GridLength(10), new GridLength(1, GridUnitType.Star) }) folders.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            MatchPicture.Tile[] BySize(params MatchPicture.Tile[][] parts) => parts.SelectMany(part => part).OrderByDescending(tile => tile.Bytes).ToArray();
            folders.Children.Add(Picture(MatchPicture.Shape.Left, small ? 110 : 210, BySize(same, changed, left)));
            var other = Picture(MatchPicture.Shape.Right, small ? 110 : 210, BySize(same, changed, right));
            Grid.SetColumn(other, 2);
            folders.Children.Add(other);
            var legend = MatchPicture.Legend(FileCategory.Images);
            legend.Margin = V.Space(0, 0, 0, 12);
            return new StackPanel { Children = { bar, folders, legend } };
        }
    }
}
