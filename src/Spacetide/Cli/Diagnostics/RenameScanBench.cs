using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;
using Spacetide.UI.Views;

namespace Spacetide.Cli
{
    /// <summary>
    /// --bench-rename-scan: everything a scan of a folder holds, added to Rename as the picker adds a whole drive: how
    /// long until the list is there, and what it takes in memory.  Only reads the folder; with --make a tree of small
    /// files is made first in a new or empty folder, and taken away again.
    /// </summary>
    static class RenameScanBench
    {
        static long Private() { using (var process = Process.GetCurrentProcess()) return process.PrivateMemorySize64; }

        static void Settle()
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        public static bool Run(StringBuilder sb, string folder, ScanMethod method, int repeat, int makeFolders, int each)
        {
            folder = Path.GetFullPath(folder);
            bool made = false;
            if (makeFolders > 0)
            {
                if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()) throw new InvalidOperationException("The folder must be empty or not exist: " + folder);
                made = true;
                Directory.CreateDirectory(folder);
                Parallel.For(0, makeFolders, new ParallelOptions { MaxDegreeOfParallelism = 8 }, f =>
                {
                    string dir = Path.Combine(folder, "Part " + (f / 100).ToString("D3"), "Folder " + f.ToString("D5"));
                    Directory.CreateDirectory(dir);
                    for (int i = 0; i < each; i++) File.WriteAllText(Path.Combine(dir, "IMG_" + i.ToString("D4") + ".JPG"), "");
                });
            }
            try
            {
                var clock = Stopwatch.StartNew();
                var tree = ScanReport.Scan(folder, method);
                double scanned = clock.Elapsed.TotalMilliseconds;
                var nodes = new List<int>(tree.Count);
                foreach (int node in tree.Descendants(tree.Root)) if (tree.IsAlive(node)) nodes.Add(node);
                sb.AppendLine($"Everything in {folder} added to Rename from its scan: {nodes.Count:N0} items, scanned in {scanned:N0} ms ({tree.ScanMethod}; {repeat} rounds, the median)");
                Settle();
                long before = Private(), heap = GC.GetTotalMemory(true);
                var protect = (Files: (Func<string, string>)Safety.CannotRenameFile, Folders: Safety.RenameFolderCheck(new (string, string)[0]));
                var there = new List<double>();
                var planned = new List<double>();
                var asked = new List<double>();
                var confirmed = new List<double>();
                int unsure = 0, differed = 0;
                long held = 0, heldHeap = 0;
                int rows = 0, folders = 0, kept = 0, gone = 0;
                for (int round = 0; round < repeat; round++)
                {
                    clock.Restart();
                    var list = RenameList.Empty.AddScanned(tree, nodes, protect.Files, protect.Folders, CancellationToken.None);
                    there.Add(clock.Elapsed.TotalMilliseconds);
                    clock.Restart();
                    var plan = RenamePlan.Make(list, new[] { new Rule(RuleKind.Add) { Text = "Trip " } }, Core.Organize.ClashMode.AddNumber);
                    planned.Add(clock.Elapsed.TotalMilliseconds);
                    (rows, folders, kept, gone) = (list.Count, list.Folders.Length, plan.Protected, plan.Gone);
                    clock.Restart();
                    list.AskChanges(again: false, CancellationToken.None);
                    asked.Add(clock.Elapsed.TotalMilliseconds);
                    unsure = list.Unsure().Count;
                    if (unsure > 20000) confirmed.Add(-1);   // (a long read of the disk: not in a measuring run)
                    else
                    {
                        clock.Restart();
                        var found = list.Compare(list.Unsure(), protect.Files, protect.Folders, CancellationToken.None);
                        differed = found.Count;
                        list.TakeOver(found, protect.Files, protect.Folders, CancellationToken.None);
                        confirmed.Add(clock.Elapsed.TotalMilliseconds);
                    }
                    plan = null;
                    Settle();
                    (held, heldHeap) = (Private() - before, GC.GetTotalMemory(true) - heap);
                    GC.KeepAlive(list);
                    list = null;
                    Settle();
                }
                double Median(List<double> times) => times.OrderBy(t => t).ElementAt(times.Count / 2);
                sb.AppendLine($"  the list is there                {Median(there),9:N0} ms   {rows:N0} rows in {folders:N0} folders ({string.Join(", ", there.Select(t => t.ToString("N0")))})");
                sb.AppendLine($"  new names for all of it          {Median(planned),9:N0} ms   {kept:N0} protected, {gone:N0} gone");
                sb.AppendLine($"  what changed since the scan      {Median(asked),9:N0} ms   {unsure:N0} folders to read");
                sb.AppendLine($"  those folders read               {Median(confirmed),9:N0} ms   {differed:N0} differ from the scan");
                // The folder given by its path, as a drop gives it: what changed in it since the scan, against all of it.
                clock.Restart();
                var changed = RenameList.ReadChanged(tree, tree.Root, protect.Files, CancellationToken.None);
                double some = clock.Elapsed.TotalMilliseconds;
                clock.Restart();
                int whole = RenameList.ReadWhole(folder, true, protect.Files, CancellationToken.None).Count;
                sb.AppendLine($"  dropped: brought up to date      {some,9:N0} ms   " + (changed is var (same, read) ? $"{read.Count:N0} folders read, {same.Count:N0} as scanned" : "Windows cannot say what changed: all of it is read"));
                sb.AppendLine($"  dropped: read from the disk      {clock.Elapsed.TotalMilliseconds,9:N0} ms   {whole:N0} folders");
                sb.AppendLine($"  the list in memory               {held / 1048576.0,9:N0} MB private, {heldHeap / 1048576.0:N0} MB on the heap");
                return true;
            }
            finally { if (made) Directory.Delete(folder, true); }
        }
    }
}
