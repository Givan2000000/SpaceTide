using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI;
using Spacetide.UI.Controls;

namespace Spacetide.Cli
{
    /// <summary>
    /// --bench-list-refresh: Refresh on Copy / Move with one large folder listed.  The folder listed again whole, as it was done
    /// before, against the way it is done now: listed for a moment, then taken from a scan that Windows' record of changes brings
    /// up to date.  Only reads.
    /// </summary>
    static class ListRefreshBench
    {
        sealed class Listed : IPickedItem
        {
            public string Path { get; set; }
            public string Name => System.IO.Path.GetFileName(Path);
            public string Contents => null;
            public bool IsFolder => true;
            public long Bytes { get; set; }
            public long FileCount { get; set; }
            public long Modified => 0;
        }

        internal static bool Run(StringBuilder sb, string scanned, string folder)
        {
            IPickedItem Whole(IPickedItem item, ScanProgress progress, CancellationToken stop)
            {
                var tree = ScanEngine.Scan(new ScanOptions { Path = item.Path, KeepRefreshState = false, Metric = SizeMetric.Logical }, progress, stop);
                return new Listed { Path = item.Path, Bytes = tree.Size[tree.Root], FileCount = tree.Files[tree.Root] };
            }
            string Said(IPickedItem item, Stopwatch clock) => string.Format(CultureInfo.InvariantCulture, "{0,10:N0} ms   {1:N0} files, {2:N0} bytes", clock.Elapsed.TotalMilliseconds, item.FileCount, item.Bytes);
            var picked = new Listed { Path = System.IO.Path.GetFullPath(folder).TrimEnd('\\') };
            var time = Stopwatch.StartNew();
            var before = Whole(picked, new ScanProgress(), default);
            time.Stop();
            sb.AppendLine($"Refresh with {picked.Path} listed");
            sb.AppendLine("  listed whole, as Windows had it in memory or not: " + Said(before, time));
            var options = Settings.Current.ScanOptionsFor(scanned);
            options.HistoryName = null;
            time.Restart();
            var scan = ScanEngine.Scan(options, new ScanProgress(), default);
            sb.AppendLine($"  the scan of {scanned} it can be taken from: {time.Elapsed.TotalSeconds:N1} s, {scan.Files[scan.Root]:N0} files, {scan.ScanMethod}");
            IPickedItem now = null;
            int listFor = QueueList.QuickLook.ListFor;
            foreach (int moment in new[] { listFor, 0 })   // (with no moment to list it, it always comes from the scan, as on a drive that has to look for it)
                for (int round = 0; round < 3; round++)
                {
                    QueueList.QuickLook.ListFor = moment;
                    QueueList.QuickLook.Used = 0;
                    var quick = new QueueList.QuickLook(new List<(string, FileTree, ScanOptions)> { (scanned, scan, options) }, Whole,
                        (item, tree, node) => new Listed { Path = item.Path, Bytes = tree.Size[node], FileCount = tree.Files[node] });
                    time.Restart();
                    now = quick.Look(picked, new ScanProgress(), default);
                    time.Stop();
                    sb.AppendLine($"  now ({(QueueList.QuickLook.Used > 0 ? "from the scan" : "listed")}{(moment == 0 ? ", no moment to list it" : "")}): " + Said(now, time));
                }
            QueueList.QuickLook.ListFor = listFor;
            time.Restart();
            var again = Whole(picked, new ScanProgress(), default);
            time.Stop();
            sb.AppendLine("  listed whole once more, all of it in Windows' memory: " + Said(again, time));
            bool same = now.FileCount == again.FileCount && now.Bytes == again.Bytes;
            sb.AppendLine("  the same files and bytes: " + (same ? "yes" : "NO (a folder that changes between the reads differs)"));
            return same;
        }
    }
}
