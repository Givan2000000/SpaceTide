using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;

namespace Spacetide.UI.Views
{
    // Two folders side by side stay up to date: they are read again when the page is come back to, when SpaceTide changed files in
    // them, and with Refresh.
    public partial class DuplicatesView
    {
        CancellationTokenSource _reading;   // the two folders are being read again
        bool _checking, _readAfter;         // contents are being compared, and the folders are read again after it

        /// <summary>SpaceTide changed files at these places; null for anywhere.</summary>
        internal void FilesChanged(IEnumerable<string> paths)
        {
            if (!IsVisible || !Comparing) return;   // (they are read again on return)
            string[] folders = ComparedFolders();
            if (paths == null || paths.Any(path => folders.Any(folder => ScanSet.Contains(folder, path) || ScanSet.Contains(path, folder)))) _ = ReadAgain(asked: false);
        }

        string[] ComparedFolders() => new[] { _searchTree.GetPath(_compare.Match.Left), _searchTree.GetPath(_compare.Match.Right) };

        void StopReading()
        {
            _reading?.Cancel();
            _reading = null;
        }

        /// <param name="asked">With Refresh: it says so when nothing changed.</param>
        async Task ReadAgain(bool asked)
        {
            if (!Comparing) return;
            StopReading();
            _readAfter = _checking;
            if (_checking) return;
            var stop = _reading = new CancellationTokenSource();
            _compare.TakeNext();
            var match = _compare.Match;
            using var working = Loading.Begin(this, Words.Get("Comparing folders…"), report: false, delayBar: true);
            _main.UpdateNavigation();
            string[] folders = null;
            try
            {
                FolderMatch now;
                int version;
                var clock = Stopwatch.StartNew();
                do
                {
                    (folders, version) = (ComparedFolders(), match.Version);
                    now = await Task.Run(() => ReadFolders(match, folders, stop.Token));
                    if (_reading != stop) return;
                }
                while (match.Version != version);   // (they changed sides meanwhile)
                if (now != null)
                {
                    _later.Add(match);
                    _compare.ShowAgain(now, clock.Elapsed);
                }
                else if (asked) _main.Toast(Words.Get("Checked again. The list is up to date."), kind: NoteKind.Done);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (_reading != stop) return;
                string gone = folders.FirstOrDefault(folder => !Core.Wsl.ReadOnly(folder) && !Directory.Exists(Core.Organize.Organizer.Long(folder)));
                if (gone != null) BackToFolders_Click(null, null);
                _main.Toast(gone != null ? string.Format(Words.Get("{0} no longer exists."), gone) : CopyStatus.Sentence(ex.Message), kind: gone != null ? NoteKind.Problem : NoteKind.Failure);
            }
            finally
            {
                if (_reading == stop) _reading = null;
                _main.UpdateNavigation();
            }
        }

        // The list is made anew, since copies went: the folders that were looked at after the search are read once more for it.
        async Task ReadLater(CancellationToken stop)
        {
            foreach (var match in _later.ToArray())
            {
                string[] folders = { _searchTree.GetPath(match.Left), _searchTree.GetPath(match.Right) };
                try
                {
                    if (await Task.Run(() => ReadFolders(match, folders, stop)) is FolderMatch now && !stop.IsCancellationRequested) match.Take(now);
                }
                catch (Exception ex) when (!(ex is OperationCanceledException)) { _later.Remove(match); }   // (what the search knows has to do)
                stop.ThrowIfCancellationRequested();
            }
        }

        /// <param name="match">What is known of them; null for nothing.</param>
        internal static FolderMatch ReadFolders(FolderMatch match, string[] folders, CancellationToken stop, ScanProgress progress = null)
        {
            // (whole drives as any scan reads them: Fast scan takes seconds where listing takes minutes)
            var options = Settings.Current.ScanOptionsFor(ScanSet.Canonical(folders), folders.All(ScanSet.IsDriveRoot) ? (ScanMethod?)null : ScanMethod.Enumerate);
            options.HistoryName = null;
            options.KeepRefreshState = false;
            var now = ScanEngine.Scan(options, progress ?? new ScanProgress(), stop);
            int left = now.FindByPath(folders[0]), right = now.FindByPath(folders[1]);
            if (left < 0 || right < 0) throw new DirectoryNotFoundException();
            return match?.Again(now, left, right, stop) ?? (match == null ? FolderMatch.Of(now, left, right, stop) : null);
        }
    }
}
