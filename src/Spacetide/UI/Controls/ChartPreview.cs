using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Controls
{
    // The same chart controls as Explore, rendered against a small, in-memory folder.
    internal sealed class ChartPreview : Border
    {
        static readonly Lazy<FileTree> Sample = new Lazy<FileTree>(BuildSample);
        readonly ChartKind _kind;
        readonly ChartDisplay _display;
        IFolderChart _chart;
        WrapPanel _key;

        public ChartPreview(ChartKind kind, ChartDisplay display = default)
        {
            _kind = kind;
            _display = display;
            SetResourceReference(CornerRadiusProperty, "Radius6");
            IsHitTestVisible = false;
            SetResourceReference(BackgroundProperty, "SegmentHostBg");
            AutomationProperties.SetName(this, string.Format(Words.Get("{0} preview using sample files"), PageCharts.NameOf(kind)));
            Update();
        }

        internal void Update()
        {
            var tree = Sample.Value;
            if (_chart == null)
            {
                _chart = CreateChart(_kind);
                var pane = new DockPanel();
                _key = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxHeight = 20, Margin = new Thickness(0, 0, 0, 3) };   // (one line: what has no room in it is left out whole)
                DockPanel.SetDock(_key, Dock.Bottom);
                pane.Children.Add(_key);
                pane.Children.Add((FrameworkElement)_chart);
                Child = pane;
                _chart.SetData(tree, tree.Root);
            }
            _chart.ShowNames = Settings.Current.ChartNames;
            var look = Settings.Current.Appearance(_kind);
            bool changes = look.Coloring == ChartColoring.Change;
            if (_kind == PageCharts.Changed && _chart is TreemapChart changed) changed.SetData(tree, tree.Root, changes ? _changes ??= SampleChanges(tree) : null);
            look.ApplyTo(_chart, _display);
            _key.Children.Clear();
            if (_chart is TreemapChart map && (_display.Legend ?? (_kind < 0 || Settings.Current.TreemapLegend)))
            {
                void Chip(string label, uint color)
                {
                    _key.Children.Add(new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Height = 20,
                        Children =
                        {
                            new Border { Width = 10, Height = 10, Margin = new Thickness(10, 0, 4, 0), Background = new SolidColorBrush(Visuals.FromArgb(color)) },
                            new TextBlock { Text = label, Foreground = Theme.Live("Text"), FontSize = 14 }
                        }
                    });
                }
                if (changes)
                    for (int i = 0; i < PageCharts.Changes.Length; i++) Chip(Words.Get(PageCharts.Changes[i]), look.Colours[i]);
                else if (map.ByExtension)
                    foreach (var item in map.ExtensionLegend(tree, tree.Root).Take(4)) Chip(item.Name, map.BranchColour(item.Slot));
                else if (map.Mode == ColorMode.Type)
                    foreach (var category in FileTypes.All.Take(4)) Chip(Words.Get(FileTypes.ShortName(category)), look.TypeColour(category));
                else if (map.Mode == ColorMode.Age)
                    for (int i = 0; i < 4; i++) Chip(Words.Get(FileTypes.AgeBucketNames[i]), look.AgeColour(i));
                else
                    for (int i = 0; i < 4; i++) Chip(tree.GetName(tree.ChildList[tree.ChildStart[tree.Root] + i]), map.BranchColour(i));
            }
        }

        TreemapChart.OwnLook _changes;

        /// <summary>As if some of the files were new, some larger than before, and so on.</summary>
        static TreemapChart.OwnLook SampleChanges(FileTree tree)
        {
            var groups = new byte[tree.Count];
            for (int id = 0; id < groups.Length; id++) groups[id] = (byte)(id * 7 / 3 % PageCharts.Changes.Length);
            return new TreemapChart.OwnLook { GroupOf = groups, Colors = () => Settings.Current.Appearance(PageCharts.Changed).ColoursFor(ChartColoring.Change), Says = id => ChangeTree.SaysOfSmall(groups[id], tree.Size[id]), SaysOfSmall = ChangeTree.SaysOfSmall };
        }

        internal static IFolderChart CreateChart(ChartKind kind)
        {
            if (kind < 0) return new TreemapChart { ExploreMode = true, Chart = kind };
            switch (kind)
            {
                case ChartKind.Pie3D:
                case ChartKind.Pie:
                case ChartKind.Sunburst: return new SunburstChart();
                case ChartKind.Treemap: return new TreemapChart { ExploreMode = true };
                case ChartKind.Icicle: return new IcicleChart();
                case ChartKind.Bars: return new BarsChart();
                case ChartKind.Bubbles: return new BubbleChart();
                case ChartKind.Flow: return new FlowChart();
                case ChartKind.Squares: return new SquaresChart();
                case ChartKind.Scatter: return new ScatterChart();
                case ChartKind.Cloud: return new CloudChart();
                case ChartKind.Timeline: return new SpreadChart { By = Spread.When };
                case ChartKind.Sizes: return new SpreadChart { By = Spread.Size };
                case ChartKind.Kinds: return new SpreadChart { By = Spread.Kind };
                case ChartKind.FolderMap: return new FolderMapChart();
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        static FileTree BuildSample()
        {
            var b = new TreeBuilder(160, 2048, false);
            int root = b.AddNode(-1, "Sample drive", NodeFlags.Directory);
            string[] folders = { "Photos", "Projects", "Movies", "Music", "Documents", "Archives" };
            string[] files = { "Coast.jpg", "Budget.xlsx", "Clip.mp4", "Song.flac", "Notes.pdf", "Backup.zip" };
            var today = DateTime.UtcNow;
            for (int i = 0; i < folders.Length; i++)
            {
                int parent = b.AddNode(root, folders[i], NodeFlags.Directory);
                for (int depth = 0; depth < 5; depth++)
                {
                    for (int f = 0; f < 3; f++)
                    {
                        int id = b.AddNode(parent, files[(i + f) % files.Length], NodeFlags.None);
                        b.Size[id] = b.Alloc[id] = (long)(9 - i) << (12 + (i * 3 + f * 4 + depth) % 14);
                        b.Modified[id] = today.AddDays(-(i * 47 + depth * 13 + f * 3)).ToFileTimeUtc();
                    }
                    if (depth < 4) parent = b.AddNode(parent, folders[(i + depth + 1) % folders.Length], NodeFlags.Directory);
                }
            }
            var tree = FileTree.Build(b, root, "Sample drive");
            tree.VolumeRoot = tree.RootPath;
            tree.VolumeFreeBytes = tree.MetricOf(root) / 4;
            tree.VolumeTotalBytes = tree.MetricOf(root) + tree.VolumeFreeBytes * 3 / 2;
            return tree;
        }
    }
}
