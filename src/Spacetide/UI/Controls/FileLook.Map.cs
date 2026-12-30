using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    // What fills a folder, or several items picked together, as the treemap of Explore: from the scan that knows it, else it is read for it.
    internal sealed partial class FileLook
    {
        /// <summary>A box of the map was clicked: this is to be gone to.</summary>
        internal event Action<string> Wanted;

        /// <summary>A folder with all that is in it.  No scan is made of it that others see: it is only looked at.</summary>
        static (FileTree, int) MapOf(string path, CancellationToken stop)
        {
            if (Wsl.IsBridgePath(path)) return (null, -1);
            var volume = VolumeInfo.ForPath(path);
            var tree = DirectoryScanner.Scan(path, volume, volume.RecommendedThreads, new ScanProgress { WorkerPriority = ThreadPriority.BelowNormal }, stop,
                Settings.Current.LogicalSize ? SizeMetric.Logical : SizeMetric.OnDisk, Settings.Current.RecentDays, look: true);
            return (tree, tree.Root);
        }

        /// <summary>Draws the map, until something else is picked.  Of a folder that is written to it is drawn again now and then.</summary>
        async Task Draw(Item item)
        {
            item.Changed = true;
            if (item.Drawing) return;   // (drawn to the end, and then once more)
            item.Drawing = true;
            using var stop = _drawing = new CancellationTokenSource();
            var token = stop.Token;
            try
            {
                while (item.Changed)
                {
                    item.Changed = false;
                    int began = Environment.TickCount;
                    var (tree, node) = await Task.Factory.StartNew(() => StuckCalls.Guard(token, _ => item.Map(token)), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                    if (item != _wanted || token.IsCancellationRequested) return;
                    if (item.Count) _much.Text = tree == null ? "–" : Format.Bytes(tree.Size[node]) + ", " + ToolList.Items((int)tree.Files[node], 0);
                    if (tree?.MetricOf(node) > 0)
                    {
                        Stage(Map(tree, node));
                        _mix.Show(tree, new[] { node });
                    }
                    if (item.Changed) await Task.Delay(Math.Max(Again, Environment.TickCount - began), token);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ScanException or ArgumentException) { if (item == _wanted && item.Count) _much.Text = "–"; }
            finally
            {
                item.Drawing = false;
                if (_drawing == stop) _drawing = null;
            }
        }

        string _mapLook;

        // Changing chart colors while a preview is open must not read the folder again.
        internal void RefreshMapLook()
        {
            if (_stage.Children.Count > 0 && _stage.Children[0] is TreemapChart map && _mapLook != map.Look.LookNow)
                ApplyMapLook(map);
        }

        void ApplyMapLook(TreemapChart map)
        {
            var look = map.Look;
            _mapLook = look.LookNow;
            look.ApplyTo(map);
            _mix.TypeColors = map.Mode == ColorMode.Type ? look : null;
            _mix.InvalidateVisual();
        }

        TreemapChart Map(FileTree tree, int node)
        {
            var map = new TreemapChart { ExploreMode = true, Chart = PageCharts.MapOf("commander"), Margin = new Thickness(-TreemapChart.Rim) };
            ApplyMapLook(map);
            map.SetData(tree, node);
            map.NodeClicked += at => { if (at >= 0 && at != node) Wanted?.Invoke(tree.GetPath(at)); };
            return map;
        }
    }
}
