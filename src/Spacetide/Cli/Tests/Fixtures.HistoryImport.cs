using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Spacetide.Core;

namespace Spacetide.Cli
{
    static partial class Fixtures
    {
        internal static void HistoryImport(StringBuilder sb, string dir, Action<bool, string> check)
        {
            sb.AppendLine("-- merge a portable copy's history --");
            const string root = @"T:\Import";
            string source = Path.Combine(dir, "old", "Data"), target = Path.Combine(dir, "shared");
            string old = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            var retention = Snapshots.ReadRetention;
            try
            {
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", source);
                Snapshots.ReadRetention = () => (0, false);
                string folder = Snapshots.DirFor(root);
                Directory.CreateDirectory(folder);
                var random = new Random(37);
                var tree = MakeTree(root, random, 600);
                var time = new DateTime(2020, 2, 1);
                string first = Path.Combine(folder, NameOf(time));
                WriteV1(first, Scan(root, time, tree));
                var legacy = HistoryCheck.ReadV1Reference(first);
                Mutate(tree, random, 5, 1, 0, 1);
                var second = Scan(root, time.AddDays(1), tree);
                Snapshots.Save(second);
                Mutate(tree, random, 5, 1, 0, 2);
                var third = Scan(root, time.AddDays(2), tree);
                Snapshots.Save(third);
                string damaged = Snapshots.Save(Scan(root, time.AddDays(3), tree));
                Snapshots.Save(Scan(root, time.AddDays(4), tree));
                check(Snapshots.List(root).Count(i => !i.IsKeyframe) == 4, "test history includes a legacy keyframe and four dependent scans");
                using (var file = File.OpenWrite(damaged)) file.SetLength(file.Length - 6);
                File.WriteAllText(Path.Combine(folder, "index.dat"), "ignore this");
                using (var scheduled = new ScanHistory(ScanHistory.Scheduled, root)) scheduled.Finish("Done", "test scan");
                using (new ScanHistory("Scan", root)) { } // interrupted
                File.WriteAllText(AppData.Sub(@"ScanHistory\broken.run"), "bad");
                Directory.CreateDirectory(AppData.Sub("cache"));
                File.WriteAllText(AppData.Sub(@"cache\old.scan"), "old");
                File.WriteAllText(AppData.Sub("settings.ini"), "old");
                var originals = Directory.GetFiles(source, "*", SearchOption.AllDirectories)
                    .ToDictionary(path => path, File.ReadAllBytes);
                using var active = new ScanHistory("Scan", root);

                Environment.SetEnvironmentVariable("SPACETIDE_DATA", target);
                bool Refused(string path)
                {
                    try { Snapshots.ImportHistory(path); return false; }
                    catch (IOException) { return true; }
                }
                using (AppData.HoldWrites(new[] { target }))
                    check(Refused(source) && !Directory.Exists(target), "Recovery's write hold blocks import before creating the target");
                bool stopped = false;
                try { Snapshots.ImportHistory(source, new CancellationToken(true)); }
                catch (OperationCanceledException) { stopped = true; }
                check(stopped && !Directory.Exists(target), "a cancelled import writes nothing");
                check(Refused(target) && Refused(dir), "the shared data folder and an enclosing folder cannot be imported");
                string link = Path.Combine(dir, "link");
                Junction(link, source);
                try { check(Refused(link), "a junction cannot redirect the selected data folder"); }
                finally { Directory.Delete(link); }
                Directory.CreateDirectory(AppData.Sub("cache"));
                string outside = Directory.CreateDirectory(Path.Combine(dir, "outside")).FullName;
                Junction(AppData.Sub("ScanHistory"), outside);
                try
                {
                    check(Refused(source) && !Directory.EnumerateFileSystemEntries(outside).Any() && !Directory.Exists(AppData.Sub("snapshots")),
                        "a linked destination stops import before any files are added");
                }
                finally { Directory.Delete(AppData.Sub("ScanHistory")); }
                File.WriteAllText(AppData.Sub(@"cache\current.scan"), "current");
                File.WriteAllText(AppData.Sub("settings.ini"), "current");
                string collision = Snapshots.Save(Scan(root, time, MakeTree(root, random, 60)));
                byte[] retained = File.ReadAllBytes(collision);
                Snapshots.ReadRetention = () => (1, true); // never enforce retention during import
                var result = Snapshots.ImportHistory(source);
                check(result == (3, 2, 0, 4), "only intact snapshots and complete or interrupted runs are imported, skipping active, damaged and dependent records");
                check(File.ReadAllBytes(collision).SequenceEqual(retained) && File.ReadAllText(AppData.Sub("settings.ini")) == "current" &&
                    File.ReadAllText(AppData.Sub(@"cache\current.scan")) == "current" && !File.Exists(AppData.Sub(@"cache\old.scan")) &&
                    !File.Exists(AppData.Sub(@"ScanHistory\saved-scans-imported")), "import preserves a conflicting scan, settings, cache and the destination's own saved-scan import");
                check(originals.Count + 1 == Directory.GetFiles(source, "*", SearchOption.AllDirectories).Length &&
                    originals.All(pair => File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)), "the portable files and index remain unchanged");
                Snapshots.ClearCaches();
                var list = Snapshots.List(root).Where(i => i.File != collision).OrderBy(i => i.Taken).ToList();
                check(list.Count == 3 && list[1].IsKeyframe && !list[2].IsKeyframe &&
                    new[] { legacy, second, third }.Select((scan, i) => HistoryCheck.Diff(scan, Snapshots.Load(list[i]))).All(diff => diff == null),
                    "a time collision starts a new chain, and all sizes and paths read back exactly");
                check(Snapshots.ImportHistory(source) == (0, 0, 5, 4) && Snapshots.List(root).Count == 4,
                    "repeating the import recognizes renamed and re-encoded snapshots and adds no duplicates");
                var runs = ScanHistory.Read(0, 10);
                check(runs.Count == 2 && runs.Any(r => r.Status == "Interrupted") &&
                    ScanHistory.Read(0, 10, true).Single().Detail == "test scan", "scan history preserves interrupted and scheduled records");
                string parent = list[1].File, scheduledFile = Directory.GetFiles(AppData.Sub("ScanHistory"), "*-scheduled.run").Single();
                Snapshots.Load(parent); // the normal reader may still have this state in its cache
                using (var file = File.OpenWrite(parent)) file.SetLength(file.Length - 6);
                byte[] partial = File.ReadAllBytes(parent);
                File.WriteAllText(scheduledFile, "different");
                var repaired = Snapshots.ImportHistory(source);
                Snapshots.ClearCaches();
                check(repaired == (2, 0, 2, 5) && File.ReadAllText(scheduledFile) == "different" &&
                    File.ReadAllBytes(parent).SequenceEqual(partial) &&
                    Snapshots.List(root).Any(i => i.Taken == third.Info.Taken && i.File != list[2].File && HistoryCheck.Diff(third, Snapshots.Load(i)) == null),
                    "a damaged base cannot block good copies of the chain, and a same-name run with different bytes is skipped without replacement");
            }
            finally
            {
                Snapshots.ReadRetention = retention;
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", old);
            }
        }
    }
}
