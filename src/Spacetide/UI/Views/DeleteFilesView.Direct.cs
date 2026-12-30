using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;
using static Spacetide.Core.FileErasure;

namespace Spacetide.UI.Views
{
    // Items picked on another page and removed right there: looked at on the drive, asked about and removed as those of the list here
    // are, which stays as it is.
    internal partial class DeleteFilesView
    {
        internal Task Remove(string page, string[] paths, bool permanent) => Remove(page, paths, new DeleteChoice(permanent ? Method.Delete : Method.Recycle), null);

        /// <param name="way">How they go: chosen in the question, from this one on.</param>
        /// <param name="asked">How much a question that was already answered was about: only for more than that it is asked again.  Null: it was not asked yet.</param>
        internal async Task Remove(string page, string[] paths, DeleteChoice way, (long Files, long Bytes)? asked)
        {
            bool permanent = !way.Recycles;
            using var stop = new CancellationTokenSource();
            Went went = null;
            try
            {
                var (batch, gone, kept) = await Reading(stop, (progress, at) => Reviewed(paths, progress, at, stop.Token), page);
                if (kept.Count > 0)
                {
                    Dialogs.Problems(_main, Words.Get(permanent ? "Nothing was deleted" : "Nothing was moved"), null, kept);
                    return;
                }
                if (batch.Length == 0) { _main.Toast(ToolList.Gone(gone)); return; }
                async Task<bool> Ask()
                {
                    if (!await _main.AnswerOn(page) || !Asked(batch, gone, 0, way, choose: true)) return false;
                    permanent = !way.Recycles;
                    return true;
                }
                if (asked is not { } most || batch.Sum(item => item.IsFolder ? (long)item.FileCount : 1) > most.Files || batch.Sum(item => item.Bytes) > most.Bytes)
                    if (!await Ask()) return;
                using var turn = _main.ScheduleWork(page, way.Action + ": " + (batch.Length == 1 ? batch[0].Name : ToolList.Items(batch.Length, batch.Count(item => item.IsFolder))), stop.Token,
                    resource: MainWindow.WorkResource.FileChanges, places: () => Places(batch, permanent), shows: true);
                if (!await turn.Ready) return;
                if (turn.Waited && await HoldMoreNow(batch, stop, page) && !await Ask()) return;
                FolderWatch.LetGo(paths);
                went = await Work(batch, way.Method, way.Passes, way.Verifies, way.Action, stop, page);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                if (!_main.IsClosed) _main.Toast(Words.Get("Deletion stopped."));
            }
            catch (Exception ex) { if (!_main.IsClosed) Dialogs.Failure(_main, Words.Get("Deletion interrupted"), CopyStatus.Sentence(ex.Message)); }
            if (went == null || _main.IsClosed) return;

            await AppState.I.TakeOff(went.Paths.Concat(went.Gone.Select(item => item.Path)).ToList());
            var parts = went.Parts.Select(part => part.Was.Path).ToList();
            var changed = parts.Concat(went.Damaged.Select(file => file.Path)).ToList();
            if (!permanent && went.Done.Length > 0) changed.AddRange(MainWindow.ChangedBins(went.Done.Select(item => item.Path)));
            if (changed.Count > 0) _main.RefreshAfterFileChanges(changed, parts);

            var outcome = Result(went);
            if (went.Paths.Count > 0 || went.Files > 0) _main.PassUndo();
            var left = went.Left.Where(item => !went.TakenOut.Contains(item.Path)).ToArray();
            if (!permanent && went.Done.Length > 0 && went.Log.File is { } log)
                _main.Toast(outcome.Title, Words.Get("Undo"), () => _ = UndoRuns.Recycled(_main, page, log, went.Log.Began, outcome.Title, ask: false), kind: NoteKind.Done);
            else if (went.Paths.Count > 0 || went.Files > 0 || left.Length == 0) _main.Toast(outcome.Title, kind: NoteKind.Done);
            if (went.Stopped) return;
            var problems = went.Stayed.Select(item => item.Path + ": " + CopyStatus.Reason(item.Why))
                .Concat(left.Select(item => item.Path + ": " + CopyStatus.Reason(went.Reason(item))))
                .Concat(went.Permanent.Select(item => item.Path + ": " + Words.Get("Deleted permanently"))).ToList();
            if (problems.Count == 0) return;
            Dialogs.Problems(_main, Words.Get(permanent ? went.Files == 0 ? "Nothing was deleted" : "Not everything was removed" : went.Done.Length == 0 ? "Nothing was moved" : "Some items were not moved"), null, problems);
            var noBin = permanent ? Array.Empty<string>() : left.Where(item => ShellRecycle.OnlyForGood(went.Reason(item))).Select(item => item.Path).ToArray();
            // (asked as any other: what is said there is that it cannot be undone)
            if (noBin.Length > 0) await Remove(page, noBin, permanent: true);
        }

        /// <summary>The items as the drive has them now, how many are gone, and those that must stay, each with why.</summary>
        static (Target[] There, int Gone, List<string> Kept) Reviewed(string[] paths, ScanProgress progress, Action<string> at, CancellationToken stop)
        {
            var there = new Target[paths.Length];
            var kept = new string[paths.Length];
            int gone = 0;
            void Try(int i, Func<Target> review)
            {
                try { there[i] = review(); }
                catch (Exception ex) when (QueueList.IsGone(ex)) { Interlocked.Increment(ref gone); }
                catch (Exception ex) when (ex is IOException or Win32Exception or UnauthorizedAccessException or CryptographicException or ScanException) { kept[i] = paths[i] + ": " + CopyStatus.Reason(ex.Message); }
            }
            Parallel.For(0, paths.Length, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = stop }, i => Try(i, () => ReviewUnlessFolder(paths[i])));
            // (a folder is read on all threads itself)
            for (int i = 0; i < paths.Length; i++)
            {
                if (there[i] != null || kept[i] != null || !Directory.Exists(Core.Organize.Organizer.Long(paths[i]))) continue;
                WorkPause.Point(stop);
                at(paths[i]);
                int n = i;
                Try(i, () => ReviewFolder(paths[n], progress: progress, stop: stop));
            }
            return (ToolList.WithoutCovered(there.Where(item => item != null).ToArray(), StringComparer.Ordinal), gone, kept.Where(why => why != null).ToList());
        }
    }
}
