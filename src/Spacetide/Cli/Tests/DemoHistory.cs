using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Spacetide.Core;
using Spacetide.Core.Scanning;

namespace Spacetide.Cli
{
    /// <summary>
    /// Example scan history for screenshots: scans a folder once, then records earlier scans of it going back a few weeks.
    /// Files changed since such a scan were not there yet, or had another size, and a few that were there are gone.
    /// Written to the data folder SPACETIDE_DATA names - run it with a scratch folder there, never the real one.
    /// Usage: --demo-history &lt;folder&gt; [--weeks 8] [--scans 26] [--drop GB] [--folders-only] - or "demo" for the made-up drive (DemoTree).
    /// --drop adds a scan 13 minutes before the current one that held that much more (a cleanup just before it).
    /// --folders-only records no single files, as SpaceTide up to 1.5.4 did.
    /// </summary>
    static class DemoHistory
    {
        public static bool Run(StringBuilder sb, string folder, int weeks, int scans, long dropGb = 0, int driveGb = 931, bool foldersOnly = false)
        {
            DemoTree.DriveGB = driveGb;
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPACETIDE_DATA")))
            {
                sb.AppendLine("Set SPACETIDE_DATA to a scratch folder first: this writes history there.");
                return false;
            }
            // "demo": the made-up drive of the README's pictures (DemoTree), as --render --demo shows it
            var t = string.Equals(folder, "demo", StringComparison.OrdinalIgnoreCase) ? DemoTree.Make(DateTime.Now) : ScanReport.Scan(folder, ScanMethod.Auto);
            var rnd = new Random(7);
            var times = Enumerable.Range(0, scans).Select(k => t.ScannedAt.AddDays(-weeks * 7 * (double)(scans - k) / scans).AddHours(rnd.NextDouble() * 10 - 5)).ToList();
            if (dropGb > 0) times.Add(t.ScannedAt.AddMinutes(-13));
            var gone = Gone(t, dropGb << 30, rnd);
            FileTree before = null;
            foreach (var time in times.Append(t.ScannedAt))
            {
                var tree = time == t.ScannedAt ? t : At(t, time, gone);
                Snapshots.Save(tree, time, true, foldersOnly ? null : new Snapshots.Earlier(new[] { before }));
                before = tree;
            }
            sb.AppendLine($"{times.Count + 1} example scans of {t.Target} written over {weeks} weeks; {gone.Count} files are gone since");
            return true;
        }

        /// <summary>The made-up drive on screen is the last scan of its example history.</summary>
        internal static void Follow(FileTree tree)
        {
            if (Snapshots.List(tree.Target).FirstOrDefault() is { } last && last.TotalAlloc == tree.Alloc[tree.Root]) tree.RecordedAt = tree.ScannedAt = last.Taken;
        }

        /// <summary>Files that were there for a while: copies of some of the drive's own, and <paramref name="drop"/> bytes of films until the end.</summary>
        static List<(int Folder, string Name, long Size, DateTime From, DateTime To)> Gone(FileTree t, long drop, Random rnd)
        {
            var gone = new List<(int, string, long, DateTime, DateTime)>();
            for (int id = 0; id < t.Count; id++)
            {
                if (t.IsDir(id) || t.Size[id] < 1 << 20 || rnd.Next(700) > 0) continue;
                string name = t.GetName(id), kind = System.IO.Path.GetExtension(name);
                var from = DateTime.FromFileTime(t.Modified[id]);
                gone.Add((t.Parent[id], name.Substring(0, name.Length - kind.Length) + " (1)" + kind, t.Size[id], from, t.ScannedAt.AddDays(-rnd.NextDouble() * 50)));
            }
            int films = t.FindByPath(@"C:\Users\Alex\Videos");
            for (int i = 1; drop > 0; i++)
            {
                long size = i == 5 ? drop : (long)(drop * (0.2 + rnd.NextDouble() * 0.3));
                gone.Add((films < 0 ? t.Root : films, "Raw footage " + i + ".mov", size, t.ScannedAt.AddDays(-45 + i * 7), t.ScannedAt.AddMinutes(-10)));
                drop -= size;
            }
            return gone;
        }

        /// <summary>The drive as a scan at that time could have found it.</summary>
        static FileTree At(FileTree t, DateTime time, List<(int Folder, string Name, long Size, DateTime From, DateTime To)> gone)
        {
            using var b = new TreeBuilder(t.Count + gone.Count, t.Count * 16, false);
            var places = new int[t.Count];
            long then = time.ToFileTimeUtc();
            void Add(int parent, string name, long size, long alloc, long modified)
            {
                int file = b.AddNode(parent, name, NodeFlags.None);
                (b.Size[file], b.Alloc[file], b.Modified[file]) = (size, alloc, modified);
            }
            places[t.Root] = b.AddNode(-1, t.GetName(t.Root), NodeFlags.Directory);
            foreach (int id in t.Descendants(t.Root))
            {
                int parent = places[t.Parent[id]];
                if (t.IsDir(id)) { places[id] = b.AddNode(parent, t.GetName(id), NodeFlags.Directory); continue; }
                double part = 1;
                if (t.Modified[id] > then)
                {
                    int kind = id % 10;   // most came since, others grew or shrank
                    if (kind < 6) continue;
                    part = kind == 9 ? 1.4 : 0.4 + kind * 0.05;
                }
                Add(parent, t.GetName(id), (long)(t.Size[id] * part), (long)(t.Alloc[id] * part) / 4096 * 4096, part == 1 ? t.Modified[id] : then);
            }
            foreach (var file in gone)
                if (file.From <= time && time < file.To) Add(places[file.Folder], file.Name, file.Size, (file.Size + 4095) / 4096 * 4096, file.From.ToFileTimeUtc());
            var tree = FileTree.Build(b, places[t.Root], t.IsSet ? "" : t.RootPath, preferFileBacked: false);
            (tree.ScannedAt, tree.VolumeTotalBytes, tree.VolumeFreeBytes) = (time, t.VolumeTotalBytes, t.VolumeFreeBytes + t.Alloc[t.Root] - tree.Alloc[tree.Root]);
            if (t.IsSet) (tree.Parts, tree.RequestedPath) = (t.Parts, t.RequestedPath);
            return tree;
        }
    }
}
