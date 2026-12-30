using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Cleanup;

namespace Spacetide.Cli
{
    /// <summary>
    /// --bench-cleaning-lists: what the rules of winapp2.ini and winapp3.ini come to on this PC, and how long each part
    /// takes.  The lists are read from a folder; nothing is downloaded and nothing is cleaned.
    /// </summary>
    static class WinappBench
    {
        internal static bool Run(StringBuilder sb, string folder, int repeat, bool every)
        {
            var own = CleanupCatalog.Build();
            foreach (string name in new[] { "Winapp2.ini", "Winapp3.ini" })
            {
                string text = File.ReadAllText(Path.Combine(folder, name));
                for (int round = 0; round < repeat; round++)
                {
                    var clock = Stopwatch.StartNew();
                    var list = WinappList.Read(text);
                    double read = clock.Elapsed.TotalMilliseconds;
                    clock.Restart();
                    var pc = new WinappPlaces();
                    var applies = list.Rules.AsParallel().AsOrdered().Where(pc.Applies).ToList();
                    double asked = clock.Elapsed.TotalMilliseconds;
                    clock.Restart();
                    var outcome = WinappStore.FindForTest(list, name, pc, own, CancellationToken.None);
                    sb.AppendLine($"{name} {list.Version}: {list.Rules.Count:N0} rules read in {read:0.0} ms, {list.Rules.Count(rule => rule.Unknown)} not understood; {applies.Count:N0} apply here, asked in {asked:0} ms; " +
                        $"{outcome.Items.Count(item => item.Rule.Entries == null)} with files, {outcome.Items.Count(item => item.Rule.Entries != null)} with registry entries, {outcome.Kept} kept in part or whole, measured in {clock.Elapsed.TotalMilliseconds:0} ms, of which {WinappStore.LookedFor.TotalMilliseconds:0} ms to look for them");
                    clock.Restart();
                    var same = SharedFiles.Among(outcome.Items);
                    sb.AppendLine($"  {outcome.Items.Where(item => item.Rule.Entries == null).Sum(item => item.Files):N0} files, {Format.Bytes(outcome.Items.Sum(item => item.Bytes))}, of which {Format.Bytes(same.Sum(one => (one.Items.Length - 1) * one.Bytes))} counted before; found in {clock.Elapsed.TotalMilliseconds:0} ms");
                    if (round < repeat - 1) continue;
                    foreach (var (items, bytes) in same.OrderByDescending(one => one.Bytes).Take(12)) sb.AppendLine($"  {Format.Bytes(bytes)} in " + string.Join(" and ", items.Select(item => item.Title)));
                    var slow = new List<(double Ms, string Name)>();
                    foreach (var item in outcome.Items)
                    {
                        clock.Restart();
                        WinappStore.Measure(item, CancellationToken.None);
                        slow.Add((clock.Elapsed.TotalMilliseconds, item.Title));
                    }
                    sb.AppendLine("  the slowest again, one by one: " + string.Join(", ", slow.OrderByDescending(one => one.Ms).Take(8).Select(one => $"{one.Name} {one.Ms:0} ms")) + $"; all {slow.Sum(one => one.Ms):0} ms");
                    var times = WinappStore.TimesForTest(list, name, new WinappPlaces(), own).ToList();
                    sb.AppendLine($"  every rule by itself, also those with nothing: {times.Sum(one => one.Look):0} ms to look, {times.Sum(one => one.Count):0} ms to count");
                    sb.AppendLine("    longest to look: " + string.Join(", ", times.OrderByDescending(one => one.Look).Take(8).Select(one => $"{one.Name} {one.Look:0} ms")));
                    sb.AppendLine("    longest to count: " + string.Join(", ", times.OrderByDescending(one => one.Count).Take(12).Select(one => $"{one.Name} {one.Count:0} ms ({one.Files:N0})")));
                    foreach (var item in outcome.Items.OrderBy(item => item.Group).ThenByDescending(item => item.Bytes))
                    {
                        sb.AppendLine($"  {(item.Rule.Entries == null ? Format.Bytes(item.Bytes) + ", " : "")}{item.Files:N0}  {item.Title}  [{item.Short}]{(item.NeedsAdmin ? "  admin" : "")}{(WinappList.IsPersonal(item) ? "  personal" : "")}");
                        if (every) foreach (string place in item.Rule.Entries?.Select(entry => entry.ToString()) ?? item.Folders) sb.AppendLine("       " + place);
                    }
                    if (!every) continue;
                    sb.AppendLine("  left out, as SpaceTide keeps the place:");
                    foreach (var rule in applies)
                    {
                        pc.Of(rule, out int kept);
                        WinappRegistry.Of(rule, out int keys);
                        if (kept + keys > 0) sb.AppendLine($"  {kept} + {keys}  {rule.Name}\n       " + string.Join("\n       ", rule.Files.Concat(rule.Registry)));
                    }
                }
            }
            return true;
        }
    }
}
