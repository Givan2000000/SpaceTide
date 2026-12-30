using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Recover;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // What is found out, and asked, before a move or rename goes back.
    internal static partial class UndoRuns
    {
        const int NamedRuns = 5;

        /// <summary>How a run goes back, and what whoever asks for it does not know yet.</summary>
        internal sealed class Way
        {
            /// <summary>Null where the record cannot be read: Undo says why.</summary>
            internal OrganizeRun.WayBack Steps;
            /// <summary>Why each item that cannot go back stays where it is, as Core says it.</summary>
            internal string[] Why = Array.Empty<string>();
            /// <summary>What later runs did that goes back before it, the last first.</summary>
            internal readonly List<string> Later = new List<string>();

            /// <summary>The records it reads and writes.</summary>
            internal static string[] Files(string journal, OrganizeRun.WayBack steps) =>
                steps == null ? new[] { journal } : steps.Parts.Select(part => part.File).Append(journal).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        static Way Find(string journal)
        {
            var way = new Way();
            try { way.Steps = OrganizeRun.FindWayBack(journal, default); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return way; }
            foreach (var part in way.Steps.Parts)
            {
                if (part.Own) continue;
                if (way.Later.Count == NamedRuns) { way.Later.Add(null); continue; }   // (they are only counted)
                var run = OrganizeRun.ReadHistoryRun(part.File);
                int all = run.Files + run.Folders - run.Restored;
                way.Later.Add(LogView.TitleOf(run) + (part.Lines.Count < all ? ": " + string.Format(Words.Get("{0} of {1}"), part.Lines.Count.ToString("N0"), all.ToString("N0")) : ""));
            }
            way.Why = way.Steps.Problems.ToArray();
            LookInBin(way.Why);
            return way;
        }

        /// <summary>The path of an item that no longer exists; null for any other reason.</summary>
        static string Missing(string why)
        {
            foreach (string gone in new[] { ": " + OrganizeRun.NoFile, ": " + OrganizeRun.NoFolder })
                if (why.EndsWith(gone, StringComparison.Ordinal)) return why.Substring(0, why.Length - gone.Length);
            return null;
        }

        /// <summary>What is gone may be in the Recycle Bin, by itself or with a folder around it: then there is a way.</summary>
        static void LookInBin(string[] why)
        {
            foreach (var drive in Enumerable.Range(0, why.Length).Where(i => Missing(why[i]) != null).GroupBy(i => Path.GetPathRoot(why[i]), StringComparer.OrdinalIgnoreCase))
            {
                HashSet<string> bin;
                try { bin = new HashSet<string>(RecycleBinList.ForDrive(drive.Key).Items.Select(item => item.Original), StringComparer.OrdinalIgnoreCase); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { continue; }
                if (bin.Count == 0) continue;
                foreach (int i in drive)
                {
                    string path = Missing(why[i]);
                    for (string at = path; at != null; at = FileTree.Above(at))
                        if (bin.Contains(at)) { why[i] = path + ": in the Recycle Bin. Restore it first, then undo again."; break; }
                }
            }
        }

        /// <summary>
        /// Looks how these runs go back, and asks: always where <paramref name="ask"/> says so, else only where later changes go
        /// back too or something has to stay.  What cannot go back at all is said, and nothing is asked.
        /// </summary>
        /// <param name="total">How many files and folders are still to go back.</param>
        /// <param name="folders">How many of them are folders; -1 when that is not known.</param>
        /// <param name="agreed">What was said yes to a while ago: asked again only if it is no longer so.</param>
        /// <returns>Null when nothing is to be done.</returns>
        internal static async Task<Way[]> Agree(MainWindow main, IReadOnlyList<string> journals, string title, int total, int folders, bool ask, Way[] agreed = null)
        {
            Way[] ways;
            using (Loading.Begin(main.ViewHost.Content as DependencyObject ?? main, Words.Get("Checking…"), report: false, delayBar: true))
                ways = await Task.Run(() => journals.Select(Find).ToArray());
            if (main.IsClosed) return null;
            if (agreed != null && ways.Zip(agreed, Same).All(same => same)) return ways;
            var why = ways.SelectMany(way => way.Why).Distinct().ToList();
            var later = ways.SelectMany(way => way.Later).ToList();
            if ((agreed != null || !ask) && why.Count == 0 && later.Count == 0) return ways;
            int left = total;
            if (ways.All(way => way.Steps != null))
            {
                left = ways.Sum(way => way.Steps.Can);
                if (left == 0 && why.Count > 0)
                {
                    Dialogs.Reasons(main, Words.Get("Cannot be undone"), title, why.ConvertAll(CopyStatus.Reason));
                    return null;
                }
            }
            string about = title;
            if (later.Count > 0)
            {
                about += "\n\n" + Words.Get("These later changes must be undone first:") + "\n" + string.Join("\n", later.Where(said => said != null).Take(NamedRuns));
                if (later.Count > NamedRuns) about += "\n" + string.Format(Words.Get("… and {0} more."), (later.Count - NamedRuns).ToString("N0"));
                about += "\n";
            }
            about += "\n" + Words.Get("Each item gets its original name and location back. SpaceTide reports any it skips.");
            if (why.Count > 0) about += "\n\n" + string.Format(Words.Get("Cannot be restored: {0}"), ToolList.Count(why.Count, "item", "items"));
            string items = left == total && folders >= 0 ? ToolList.Items(total, Math.Min(total, folders)) : ToolList.Count(left, "item", "items");
            return Dialogs.Confirm(main, Question(items, left), about, Answer, review: why.Count > 0,
                items: why.Count > 0 ? Dialogs.Reasons(why.ConvertAll(CopyStatus.Reason)) : null) ? ways : null;
        }

        static bool Same(Way one, Way other)
        {
            if (one.Steps == null || other.Steps == null) return one.Steps == other.Steps;
            var (a, b) = (one.Steps.Parts, other.Steps.Parts);
            return a.Count == b.Count && one.Steps.Can == other.Steps.Can && one.Why.SequenceEqual(other.Why) &&
                a.Zip(b, (x, y) => x.File == y.File && x.Lines.SequenceEqual(y.Lines)).All(same => same);
        }
    }
}
