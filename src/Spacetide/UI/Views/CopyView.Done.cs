using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // What a run did, shown in the place of the list: every item with its result, what was not done and why first.
    internal partial class CopyView
    {
        /// <summary>The journal of the move whose result is on show; null when there is nothing to take back.</summary>
        string _undo;
        /// <summary>What that move took off the list, which its Undo gives back.</summary>
        Item[] _taken;
        /// <summary>What the run was given and did not do, by path; null for all that is still listed.  (What it left because
        /// a file was there, as chosen, is done.)</summary>
        HashSet<string> _left;
        string _target = "";

        /// <summary>What a run did with each item.  Gone through on a thread of its own: the plan can hold a million files.</summary>
        static Outcome Result(CopyResult r, CopyPlan plan, Item[] batch, CopyItems items, TimeSpan took, out Went[] ways)
        {
            // a folder no scan knew has its size from what was gone through (one that changed places in one step was not)
            var sized = batch;
            if (plan.WholeFolders == 0 && batch.Any(item => item.IsFolder && item.Bytes < 0))
                sized = batch.Select((item, k) => item.Bytes >= 0 || !item.IsFolder ? item :
                    new Item(item.Path, true, items?.Size(k) ?? plan.Bytes + plan.KeptBytes, modified: item.Modified)).ToArray();
            // (of a folder with more in it than this run did: how much it did; an item alone is all of the run)
            long Did(int k) => items == null ? r.Failed == 0 ? r.Bytes : 0 : items.Planned(k) && items.Progress(k) is var went && went.Failed == 0 && went.Bytes > 0 ? went.DoneBytes : 0;
            if (items != null || batch.Length == 1)
                sized = sized.Select((item, k) => item.IsFolder && Did(k) is > 0 and var done && done < item.Bytes ?
                    new Item(item.Path, true, done, item.FileCount, modified: item.Modified) : item).ToArray();
            ways = batch.Select((item, k) => items != null ? items.How(k, r) : r.Failed + r.Kept != 0 || r.Stopped ? Went.InPart :
                r.Skipped > 0 && item.IsFolder && r.Files + r.Moved + r.Removed == 0 ? Went.Left : Went.All).ToArray();
            long bytes = 0;
            var stayed = r.Skipped > 0 ? plan.Stayed((d, part, i) => items?.StateOf(d, part, i) == CopyItems.Off, out bytes) : null;
            return Result(r, plan, sized, took, ways, stayed, bytes);
        }

        /// <param name="stayed">The first files that stayed because their names were taken, and in <paramref name="stayedBytes"/> the size of all of them.</param>
        static Outcome Result(CopyResult r, CopyPlan plan, Item[] batch, TimeSpan took, Went[] ways, IEnumerable<(string Path, long Size, long Modified)> stayed = null, long stayedBytes = 0)
        {
            bool move = r.Move;
            long files = move ? r.Moved + r.Removed : r.Files, notDone = r.Failed + r.Kept;
            var outcome = new Outcome { Took = took, Places = Words.Get("Current location") };
            string amount = ToolList.Items(files + r.FoldersMoved, r.FoldersMoved);
            // (a folder that changed places in one step is not in the bytes of the run, and how much is in it is not always known)
            bool whole = r.FoldersMoved > 0, sized = !whole || notDone + r.Skipped == 0 && !r.Stopped && batch.All(item => item.Bytes >= 0);
            long bytes = r.Bytes > 0 && !(whole && sized) ? r.Bytes : batch.Sum(item => Math.Max(0, item.Bytes));
            outcome.Amount = amount;
            outcome.Did = files + r.FoldersMoved > 0;
            outcome.Bytes = outcome.Did ? bytes : 0;
            if (outcome.Did) outcome.Lasting = move ? Words.Get("Cannot be undone") : Words.Unended(Words.Get("The originals are kept in their original location."));
            outcome.Title = (r.Stopped ? Words.Get("Stopped.") + " " : "") + (!outcome.Did ? Words.Get(move ? "Nothing was moved" : "Nothing was copied") : !sized ? string.Format(Words.Get("Moved {0}"), amount) :
                string.Format(Words.Get(move ? "Moved {0}, {1}" : "Copied {0}, {1}"), amount, Format.Bytes(outcome.Bytes)));

            var problems = new List<string>();
            if (r.Failed > 0) problems.Add(string.Format(Words.Get(move ? "{0} not moved" : "{0} not copied"), r.Failed.ToString("N0")));
            if (r.Kept > 0) problems.Add(string.Format(Words.Get("{0} copied, original kept"), r.Kept.ToString("N0")));
            if (problems.Count > 0) outcome.Problem = string.Join(", ", problems);
            var said = CopyStatus.Notes(r);
            if (r.Verified && !r.Stopped && r.Files > 0 && r.Checked >= r.Bytes && notDone == 0 && r.StreamsLost == 0) said.Insert(0, Words.Get("Every copy was verified."));
            if (said.Count > 0) outcome.Note = string.Join(" ", said);

            // each file that went wrong, with its reason
            string Here(IPickedItem item) => FileTree.FolderOf(item.Path);
            var why = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string error in r.Errors)
            {
                int line = error.IndexOf('\n');
                string path = line < 0 ? error : error.Substring(0, line);
                if (why.ContainsKey(path)) continue;
                why[path] = line < 0 ? "" : CopyStatus.Sentence(error.Substring(line + 1));
            }
            var given = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in batch)
                if (why.ContainsKey(item.Path)) given[item.Path] = item;
            var folders = new HashSet<string>(Enumerable.Range(0, plan.Folders).Where(plan.FolderFailed).Select(d => plan.From[d]), StringComparer.OrdinalIgnoreCase);
            var failed = why.Keys.Select(path => given.TryGetValue(path, out var item) ? item : new Item(path, folders.Contains(path), -1)).ToList();
            if (r.ErrorCount > 0)
                outcome.Groups.Add(new Outcome.Group(Words.Get(move ? "Not moved" : "Not copied"), ToolList.Count(r.ErrorCount, "item", "items"),
                    Words.Get(move ? "Not moved" : "Not copied"), "IcAlert", "DangerText", true, failed, item => why[item.Path], Here, r.ErrorCount));
            // (left as chosen, and the line over the list says why: no trouble)
            var skipped = (stayed ?? Array.Empty<(string, long, long)>()).Select(file => new Item(file.Path, false, file.Size, modified: file.Modified)).ToList();
            var there = new HashSet<string>(skipped.Select(item => item.Path), StringComparer.OrdinalIgnoreCase);

            // the picked items themselves
            var part = new List<Item>();
            var all = new List<Item>();
            var off = new List<Item>();
            var never = new List<Item>();
            for (int k = 0; k < batch.Length; k++)
            {
                var item = batch[k];
                var how = ways[k];
                // (what failed or was skipped by itself has its line with those)
                bool file = how == Went.InPart && !item.IsFolder;
                if (how == Went.Left || there.Contains(item.Path) || file || how == Went.InPart && why.ContainsKey(item.Path)) outcome.Left.Add(item.Path);
                if (how == Went.Left) continue;   // (its files are among those skipped)
                if (how != Went.TakenOut && (why.ContainsKey(item.Path) || there.Contains(item.Path))) continue;
                if (file)
                {   // (there is no part of a file: the run was stopped before it, or it is one of those that failed, of which the first are listed)
                    if (r.Stopped) never.Add(item);
                    continue;
                }
                if (how == Went.All && item.IsFolder && failed.Exists(file => PathScope.IsUnder(file.Path, item.Path))) how = Went.InPart;
                (how == Went.All ? all : how == Went.InPart ? part : off).Add(item);
            }
            string target = plan.Target;   // (the result stays on show, and must not hold the plan)
            string To(IPickedItem item) => target;
            void Group(string title, string word, string icon, string ink, List<Item> these, bool arrived)
            {
                if (these.Count > 0)
                    outcome.Groups.Add(new Outcome.Group(Words.Get(title), ToolList.Items(these.Count, these.Count(item => item.IsFolder)), Words.Get(word), icon, ink, ink != "Success",
                        these, null, arrived ? To : Here));
            }
            Group(move ? "Not moved" : "Not copied", move ? "Not moved" : "Not copied", "IcAlert", "Warning", never, arrived: false);
            Group(move ? "Moved in part" : "Copied in part", "In part", "IcAlert", "Warning", part, arrived: true);
            Group("Taken out of this run", "Left out", "IcClose", "Text2", off, arrived: false);
            Group(move ? "Moved" : "Copied", move ? "Moved" : "Copied", "IcCheck", "Success", all, arrived: true);
            if (r.Skipped > 0)
                outcome.Groups.Add(new Outcome.Group(Words.Get("Skipped"), ToolList.Count(r.Skipped, "file", "files"), Words.Get("Skipped"), "IcInfo", "Text2", false,
                    skipped, null, Here, r.Skipped, stayedBytes) { Open = false });
            return outcome;
        }

        /// <summary>The result, in the place of the list; in a passing word while another page is open.</summary>
        void Show(Outcome outcome, string target, CopyPlan.Earlier rest)
        {
            _target = target;
            Picked.ShowOutcome(outcome, _left);
            _rest = rest;
            SayRetry();
            UndoRun.Visibility = _undo != null ? Visibility.Visible : Visibility.Collapsed;
            AsAdmin.Visibility = outcome.LacksRights && _refused == null ? Visibility.Visible : Visibility.Collapsed;
            OpenTarget.Visibility = target.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            OpenTarget.ToolTip = target;
            UpdateBar();
            _main.RememberResult(this, outcome, target);
            outcome.Record("copy");
            if (_main.ViewHost.Content != this)
                _main.Toast(outcome.Problem == null ? outcome.Title : outcome.Title + ". " + outcome.Problem, Words.Get("Show"), () => _main.SelectTransfer(this), kind: outcome.Problem == null ? NoteKind.Done : NoteKind.Problem);
        }

        void SayRetry()
        {
            Retry.Visibility = Picked.Left != null ? Visibility.Visible : Visibility.Collapsed;
            // (of a folder only the files that were not done)
            Retry.Content = string.Format(Words.Get("Retry {0}"), _rest?.Files > 0 ? ToolList.Count(_rest.Files, "file", "files") : Picked.Left);
        }

        void Retry_Click(object sender, RoutedEventArgs e)
        {
            if (_refused != null)
            {
                _ = FinishRefused();
                return;
            }
            var rest = _rest;
            if (Picked.ChooseLeft() && Go.IsEnabled) Start(rest);
        }

        void AsAdmin_Click(object sender, RoutedEventArgs e) => QueueList.AskForRights(_main);

        void OpenTarget_Click(object sender, RoutedEventArgs e) => Actions.OpenFolder(_target);

        internal Task FollowUndo(string journal, IEnumerable<string> restored) =>
            string.Equals(_undo, journal, StringComparison.OrdinalIgnoreCase)
                ? ToolList.ListAgain(_queue, _taken, restored, Picked) : Task.CompletedTask;

        async void UndoRun_Click(object sender, RoutedEventArgs e)
        {
            UndoRun.IsEnabled = false;
            try
            {
                string journal = _undo;
                var run = await Task.Run(() => Core.Organize.OrganizeRun.ReadHistoryRun(journal));
                if (run != null) await UndoRuns.Moved(_main, "copy", journal, LogView.TitleOf(run), run.Files + run.Folders - run.Restored, folders: run.RemainingFolders);
            }
            finally { UndoRun.IsEnabled = !_permitting; }
        }
    }
}
