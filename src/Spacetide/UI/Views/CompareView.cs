using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>The folders of two panels of Commander side by side: every file of both, also those in the folders inside, as the
    /// drives have them now.  The list is that of the Duplicates page; it is in a window of its own (<see cref="CompareWindow"/>).</summary>
    internal sealed partial class CompareView : UserControl, IRefreshable, IThemeAware, IHoldsWork
    {
        internal const string Page = "compare";
        readonly MainWindow _main;
        readonly SearchBox _box = new SearchBox { Tag = SearchBox.OfPaths, Answers = NameSearch.RowFacts.Size | NameSearch.RowFacts.Date | NameSearch.RowFacts.Path | NameSearch.RowFacts.Name };
        readonly FolderCompare _lines;
        string[] _folders;
        FileTree _tree;                      // the first reading: the two folders are of it
        CancellationTokenSource _reading;
        bool _checking;                      // contents are being compared

        /// <summary>Where the card of what is at work stands.</summary>
        internal ContentControl Card { get; set; }
        /// <summary>Whether it can be read again is another answer now.</summary>
        internal Action Changed;
        /// <summary>There is nothing to show: the first reading was stopped, or did not work.</summary>
        internal Action Dropped;

        internal CompareView(MainWindow main)
        {
            _main = main;
            Content = _lines = new FolderCompare(CheckContents, main, _box, this) { Visibility = Visibility.Collapsed };
            _lines.Top.Box = _box;
            _box.FilterChanged += (s, e) => { if (_tree != null) _lines.Filter(); };
        }

        internal FolderCompare Lines => _lines;

        /// <summary>Its window stays, and what is in it, when that of the app goes to the notification area.</summary>
        public bool HoldsWork => true;

        /// <summary>A first reading or a check is under way: Esc does not end it.</summary>
        internal bool Works => _checking || _reading != null && _tree == null;

        internal void FocusBox()
        {
            _box.Focus();
            _box.SelectAll();
        }

        /// <summary>Compares two folders.  The same two again are only read again.</summary>
        internal Task Show(string left, string right)
        {
            if (_folders != null && _folders.SequenceEqual(new[] { left, right }, StringComparer.OrdinalIgnoreCase) && (_reading != null || _tree != null))
                return CanRefresh ? Read(false) : Task.CompletedTask;
            if (_checking) _main.StopComparing();
            (_folders, _tree, _lines.Visibility) = (new[] { left, right }, null, Visibility.Collapsed);
            _box.Clear();
            return Read(false);
        }

        internal void Stop() => _reading?.Cancel();

        public bool CanRefresh => _tree != null && !_checking;
        public string RefreshTip => Words.Get("Compare both folders again") + " (F5).";
        public void Refresh() => _ = Read(true);
        public void ThemeChanged() { if (_tree != null) _lines.UnitsChanged(); }

        async Task<bool> CheckContents(FolderMatch match, bool all)
        {
            bool reads = _reading != null;
            _reading?.Cancel();
            _checking = true;
            Changed?.Invoke();
            try { return await FolderCompare.CheckContents(_main, Page, match, all, Card, _lines); }
            finally
            {
                _checking = false;
                Changed?.Invoke();
                if (reads && match == _lines.Match) _ = Read(false);
            }
        }

        /// <param name="asked">With Refresh: it says so when nothing changed.</param>
        async Task Read(bool asked)
        {
            _reading?.Cancel();
            var stop = _reading = new CancellationTokenSource();
            bool first = _tree == null;
            var clock = Stopwatch.StartNew();
            _lines.TakeNext();
            var match = first ? null : _lines.Match;
            if (match != null) _folders = new[] { _tree.GetPath(match.Left), _tree.GetPath(match.Right) };     // (they can have changed sides)
            var folders = _folders;
            int version = match?.Version ?? 0;
            var progress = new ScanProgress { Pause = first ? new WorkPause() : null };
            var working = Loading.Begin(this, Words.Get("Comparing folders…"), report: !first, delayBar: true);
            BusyCard card = null;
            IDisposable telling = null;
            Changed?.Invoke();
            try
            {
                var work = Task.Run(() => DuplicatesView.ReadFolders(match, folders, stop.Token, progress));
                // the first time there is nothing to look at yet: a card says how far it is, unless it is done in a moment
                if (first && await Task.WhenAny(work, Task.Delay(240)) != work && !stop.IsCancellationRequested)
                {
                    working.Dispose();
                    string doing = Words.Get("Comparing folders…");
                    card = _main.ShowBusy(Page, doing, stop.Cancel, holdsResults: false, pause: progress.Pause, place: Card,
                        about: Words.Get("Shows all files of both side by side, also those in the folders inside."));
                    void Tell() => card.Update(doing, progress.Fraction, string.Format(Words.Get("{0} files listed"), Interlocked.Read(ref progress.Files).ToString("N0")) + "\n" + progress.CurrentPath);
                    Tell();
                    telling = CopyView.Every(150, Tell);
                }
                var now = await work;
                if (_reading != stop || stop.IsCancellationRequested) return;
                if (match != null && match.Version != version) _ = Read(asked);      // (they changed sides meanwhile)
                else if (match == null)
                {
                    var listed = new TaskCompletionSource<bool>();
                    _lines.Show(_tree = now.Tree, now, clock.Elapsed, () => listed.TrySetResult(true));
                    await listed.Task;
                    _lines.Visibility = Visibility.Visible;
                }
                else if (now != null) _lines.ShowAgain(now, clock.Elapsed);
                else if (asked) _lines.Tell(Words.Get("Checked again. The list is up to date."), passes: true);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (_reading != stop || stop.IsCancellationRequested) return;
                string gone = folders.FirstOrDefault(folder => !Directory.Exists(Core.Organize.Organizer.Long(folder)));
                string said = gone != null ? string.Format(Words.Get("{0} no longer exists."), gone) : CopyStatus.Sentence(ex.Message);
                if (gone == null) ErrorLog.Add(Page, said, folders.Select(folder => (folder, "")));
                if (first) _main.Toast(said, kind: NoteKind.Problem);     // (its window goes)
                else _lines.Tell(said, warns: true);
            }
            finally
            {
                telling?.Dispose();
                card?.Dispose();
                working.Dispose();
                if (_reading == stop)
                {
                    _reading = null;
                    Changed?.Invoke();
                    if (_tree == null) Dropped?.Invoke();
                }
            }
        }
    }
}
