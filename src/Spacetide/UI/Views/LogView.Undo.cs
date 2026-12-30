using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Recover;

namespace Spacetide.UI.Views
{
    // Undo: names and folders from the journal of a rename or move, recycled files from the Recycle Bin.
    public partial class LogView
    {
        void Undo_Click(object sender, RoutedEventArgs e) => Undo(Chosen1());

        void RowUndo_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is not LogRow row) return;
            Choose(row.Place);   // (the log stays at it when it is read again)
            Undo(row.Entry);
        }

        async void Undo(LogEntry entry)
        {
            if (entry?.Undo == null || entry is not ActionSource.Entry { Action: var action } done) return;
            if (action.Run is OrganizeRun.Run run)
                await UndoRuns.Moved(_main, _source.Key, run.File, TitleOf(run), run.Files + run.Folders - run.Restored, Reload, run.RemainingFolders);
            else await UndoRuns.Recycled(_main, _source.Key, action.Removal.File, action.When, done.Named, () =>
            {
                // An empty bin leaves the journal unchanged, so a reload alone can keep the same row.
                if (done == _detailed && _opening != null) LookInBin(done, _opening.Token);
                Reload();
            });
        }

        /// <summary>What a run did, in the reader's words and with the items it really did: its own title was written before it
        /// began, in the language of its day.</summary>
        internal static string TitleOf(OrganizeRun.Run run)
        {
            string folder = ActionSource.MovedTo(run), what = ToolList.Items(run.Files + run.Folders, run.Folders);
            if (folder == null && (run.Kind == OrganizeRun.RunKind.Unknown || run.Files + run.Folders == 0)) return run.Title;
            if (run.Kind == OrganizeRun.RunKind.Rename) return run.Folder == null ? string.Format(Words.Get("Renamed {0}"), what)
                : string.Format(Words.Get("Renamed {0} in {1}"), what, FileTree.NameIn(run.Folder.TrimEnd('\\')) is { Length: > 0 } name ? name : run.Folder);
            return folder?.Length > 0 ? string.Format(Words.Get("Moved {0} to {1}"), what, folder) : string.Format(Words.Get("Moved {0}"), what);
        }

        // One lookup of each drive per refresh, even when many runs used that bin.
        sealed class BinLookup : Dictionary<string, ILookup<string, RecycleBinList.Item>>
        {
            internal BinLookup() : base(StringComparer.OrdinalIgnoreCase) { }
        }

        static (int Found, int All) InBin(ActionSource.Entry entry, BinLookup bins, CancellationToken stop)
        {
            var items = FileHistory.RecycledItems(entry.Action.Removal.File);
            int found = 0;
            long when = entry.When.ToFileTime();
            foreach (var drive in items.GroupBy(i => Path.GetPathRoot(i.Path), StringComparer.OrdinalIgnoreCase))
            {
                stop.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(drive.Key)) return (0, 0);
                if (!bins.TryGetValue(drive.Key, out var bin))
                {
                    var result = RecycleBinList.ForDrive(drive.Key);
                    if (result.Unreadable == 0 && Directory.Exists(result.Folder ?? drive.Key))
                        bin = result.Items.ToLookup(item => item.Original, StringComparer.OrdinalIgnoreCase);
                    bins.Add(drive.Key, bin);
                }
                if (bin == null) return (0, 0);
                found += drive.Count(i => RecycleBinList.OfRun(bin[i.Path], i.At, when) is { Present: true });
            }
            return (found, items.Count);
        }

        // An empty operation can leave a drive out. Check older runs against the actual bin
        // before offering Undo, without requiring the user to select each row first.
        static void AfterEmpty(List<LogEntry> all, CancellationToken stop)
        {
            DateTime emptied = DateTime.MinValue;
            foreach (ActionSource.Entry entry in all)
                if (entry.Action.Removal is { EmptiedItems: > 0 } && entry.When > emptied) emptied = entry.When;
            if (emptied == DateTime.MinValue) return;
            var bins = new BinLookup();
            foreach (ActionSource.Entry entry in all)
            {
                stop.ThrowIfCancellationRequested();
                if (entry.When > emptied || entry.Action.Removal == null || entry.Undoable <= 0) continue;
                try
                {
                    var (there, count) = InBin(entry, bins, stop);
                    if (count > 0 && there == 0) entry.MissingFromBin = true;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } // No evidence either way.
            }
        }

        /// <summary>Says how many of the recycled files are still in the Recycle Bin: only those can come back.</summary>
        async void LookInBin(ActionSource.Entry entry, CancellationToken stop)
        {
            try
            {
                await Task.Delay(250, stop);   // (not for each entry the arrow keys go over)
                var (there, all) = await Task.Run(() => InBin(entry, new BinLookup(), stop), stop);
                if (stop.IsCancellationRequested || entry != _detailed || all == 0) return;
                bool changed = entry.MissingFromBin != (there == 0);
                entry.MissingFromBin = there == 0;
                ShowFacts(entry);
                ShowChosen();
                if (changed && Picked(StatePicker) != null) Filter();
                AddFact(Words.Get("Now"), there == all ? Words.Get("Everything is still in the Recycle Bin")
                    : there == 0 ? Words.Get("No longer in the Recycle Bin") : string.Format(Words.Get("{0} of {1} are still in the Recycle Bin"), there.ToString("N0"), all.ToString("N0")),
                    there == all ? "Success" : "Warning");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // (a drive that is not there: nothing to say)
        }
    }
}
