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
            else await UndoRuns.Recycled(_main, _source.Key, action.Removal.File, action.When, done.Named, Reload);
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

        /// <summary>Says how many of the recycled files are still in the Recycle Bin: only those can come back.</summary>
        async void LookInBin(FileHistory.Removal run, DateTime when, CancellationToken stop)
        {
            try
            {
                await Task.Delay(250, stop);   // (not for each entry the arrow keys go over)
                var (there, all) = await Task.Run(() =>
                {
                    var items = FileHistory.RecycledItems(run.File);
                    int found = 0;
                    foreach (var drive in items.GroupBy(i => Path.GetPathRoot(i.Path), StringComparer.OrdinalIgnoreCase))
                    {
                        stop.ThrowIfCancellationRequested();
                        var bin = RecycleBinList.ForDrive(drive.Key).Items.ToLookup(item => item.Original, StringComparer.OrdinalIgnoreCase);
                        found += drive.Count(i => RecycleBinList.OfRun(bin[i.Path], i.At, when.ToFileTime()) != null);
                    }
                    return (found, items.Count);
                }, stop);
                if (stop.IsCancellationRequested) return;
                AddFact(Words.Get("Now"), there == all ? Words.Get("Everything is still in the Recycle Bin")
                    : there == 0 ? Words.Get("No longer in the Recycle Bin") : string.Format(Words.Get("{0} of {1} are still in the Recycle Bin"), there.ToString("N0"), all.ToString("N0")),
                    there == all ? "Success" : "Warning");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // (a drive that is not there: nothing to say)
        }
    }
}
