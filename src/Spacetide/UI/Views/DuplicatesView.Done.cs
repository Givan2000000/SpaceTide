using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // What a run did, in place of the list until one goes back to it: every copy with what became of it, what each drive has now, and Undo.
    public partial class DuplicatesView
    {
        sealed class DoneRun
        {
            internal List<GoingCopy> Going;
            internal readonly HashSet<GoingCopy> Linked = new HashSet<GoingCopy>();
            internal bool Links, Permanent, Stopped, Emptied;
            internal int Recycled;
            /// <summary>Those Windows had no bin for: they can still be deleted for good.</summary>
            internal readonly HashSet<DupFile> NoBin = new HashSet<DupFile>();
            internal string Error, Log;
            internal DateTime Began;
            internal TimeSpan Took;
            internal Button Undo;
            internal ScrollViewer Space;
            internal SearchBox Filter;
            internal CopyTable Table;
            internal IEnumerable<GoingCopy> Went => Going.Where(c => c.Done != null);
        }

        DoneRun _done;

        void ShowDone(DoneRun run)
        {
            _done = run;
            ListSets();
            var table = run.Table = new CopyTable(run.Going, results: true);
            run.Filter = new SearchBox { Tag = SearchBox.OfPaths, Answers = FilterBox.Answers };
            table.UseFilter(run.Filter);
            table.Filtered += () => { if (_done == run) ShowFiltered(); };
            PathCopy.Attach<GoingCopy>(table.List, copy => copy.Path);
            // The chart describes remaining duplicates. Keep the result table and
            // the free-space figures together until the user returns to the list.
            var results = new DockPanel();
            run.Space = new ScrollViewer
            {
                MaxHeight = 118, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(12, 0, 12, 8), Visibility = run.Went.Any() ? Visibility.Visible : Visibility.Collapsed
            };
            DockPanel.SetDock(run.Space, Dock.Top);
            results.Children.Add(run.Space);
            results.Children.Add(table);
            DoneHost.Content = results;
            OtherStrip.Content = DoneStrip(run);
            ShowState();
            if (_main.ViewHost.Content != this && !_main.IsClosed) _main.Toast(DoneTitle.Text, Words.Get("Show"), () => _main.ShowView("dupes"), kind: NoteKind.Done);
            _ = ReadDrives();
        }

        void BackToList_Click(object sender, RoutedEventArgs e) => LeaveDone(Words.Get("No more copies"), Words.Get("Every set is down to one file. Search again to see what else there is."));

        void LeaveDone(string none, string why)
        {
            _done = null;
            DoneHost.Content = OtherStrip.Content = null;
            if (_groups.Count == 0) ClearResults(none, why);
            else ShowResults();
        }

        void ShowDoneHead()
        {
            var run = _done;
            int went = run.Went.Count(), left = run.Going.Count - went;
            string bytes = Format.Bytes(run.Went.Sum(c => c.Bytes));
            string said = went == 0 ? Words.Get("Nothing was changed")
                : string.Format(Words.Get(run.Links ? went == 1 ? "Replaced 1 copy, {1} freed" : "Replaced {0} copies, {1} freed"
                    : run.Permanent ? went == 1 ? "Deleted 1 copy, {1}" : "Deleted {0} copies, {1}"
                    : went == 1 ? "Moved 1 copy to the Recycle Bin, {1}" : "Moved {0} copies to the Recycle Bin, {1}"), went.ToString("N0"), bytes);
            int erased = run.Links || run.Permanent ? 0 : went - run.Recycled;
            if (erased > 0) said += ", " + Copies(erased, "1 of them deleted permanently", "{0} of them deleted permanently");
            if (left > 0) said += ". " + Copies(left, "1 was skipped", "{0} were skipped");
            DoneTitle.Text = said;
            Spent.Show(run.Took);
            Tabs.Visibility = ShowOptions.Visibility = Alike.Visibility = SelectTools.Visibility = ColumnsButton.Visibility = ClearList.Visibility = Visibility.Collapsed;
            SourceNote.Text = "";
            ResultSummary.Text = _groups.Count == 0 ? Words.Get("No sets are left") : Copies(_groups.Count, "1 set is left", "{0} sets are left");
            BackToList.Visibility = DoneTitle.Visibility = Visibility.Visible;
        }

        FrameworkElement DoneStrip(DoneRun run)
        {
            var line = new DockPanel();
            int went = run.Went.Count();
            string about = run.Recycled > 0 ? Words.Get("You can restore them until you empty the Recycle Bin") : went == 0 ? null
                : Words.Get(run.Emptied ? "Recycle Bin emptied" : run.Links ? "Every path still opens its file" : "Deleted permanently");
            string under = run.Recycled > 0 || run.Links ? null : Words.Get("This cannot be undone.");
            // what stayed, and what kept most of it
            if (went < run.Going.Count)
            {
                under = Copies(run.Going.Count - went, "1 was skipped", "{0} were skipped") + ": " + run.Going.Where(copy => copy.Done == null).GroupBy(copy => copy.Problem).OrderByDescending(same => same.Count()).First().Key;
                if (about == null) (about, under) = (under, null);
            }
            if (run.NoBin.Count > 0)
            {
                var rest = V.Button(Copies(run.NoBin.Count, "Delete permanently…", "Delete {0} permanently…"), async (s, e) => await Remove(hardLink: false, permanent: true, only: run.NoBin), "Danger");
                rest.ToolTip = Words.Get("Skip the Recycle Bin. This cannot be undone.");
                Put(rest);
            }
            if (run.Recycled > 0)
            {
                var empty = V.Button(Words.Get("Empty Recycle Bin…"), async (s, e) => await EmptyBin(), "Danger");
                var undo = V.Button(Copies(run.Recycled, "Undo 1 copy", "Undo {0} copies"), async (s, e) => await Undo(run), "Primary", icon: "IcUndo");
                undo.IsEnabled = run.Log != null;
                undo.ToolTip = Words.Get("Undo") + " (Ctrl+Z)";
                run.Undo = undo;
                Put(undo);
                Put(empty);
            }
            var search = new Grid { Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(search, Dock.Right);
            search.Children.Add(PageBar.Free(FindTools));
            line.Children.Add(search);
            var said = new ChosenCard { Margin = new Thickness(0, 0, 2, 0) };
            said.Show(went < run.Going.Count ? ItemSymbol.Sign("IcAlert", "Warning") : ItemSymbol.Sign("IcCheck", "Success"), about, under);
            line.Children.Add(said);
            return new Border { Style = V.StyleOf("PageStrip"), Child = line };

            void Put(Button button)   // (the first is at the far right)
            {
                DockPanel.SetDock(button, Dock.Right);
                button.VerticalAlignment = VerticalAlignment.Center;
                button.Margin = new Thickness(8, 0, 0, 0);
                line.Children.Add(button);
            }
        }

        async Task Undo(DoneRun run)
        {
            await UndoRuns.Recycled(_main, "dupes", run.Log, run.Began, DoneTitle.Text);
        }

        internal async Task FollowUndo(string file, bool fromHere)
        {
            if (_done == null || !string.Equals(_done.Log, file, StringComparison.OrdinalIgnoreCase)) return;
            // they are in no set any more, nor in the scan that was searched: a short search lists them again at once
            bool again = fromHere && _took < TimeSpan.FromSeconds(10) && string.Equals(_searched.Target, _target, StringComparison.OrdinalIgnoreCase) && !_groups.Any(group => group.Files.Any(file => file.Selected));
            _stale = Words.Get("Copies were put back. Search again.");
            LeaveDone(Words.Get("The copies are back"), Words.Get("Search again to list them."));
            if (again) await Search(again: true);
        }

        async Task EmptyBin()
        {
            var owner = Window.GetWindow(this);
            if (!Dialogs.Confirm(owner, Words.Get("Empty the Recycle Bin?"), Words.Get("Everything in the Recycle Bin, on all drives, will be deleted permanently. These copies can't be restored after that."),
                    Words.Get("Empty Recycle Bin"), danger: true, review: true)) return;
            IntPtr hwnd = new WindowInteropHelper(owner).Handle;
            bool emptied;
            using (_main.ShowBusy("dupes", Words.Get("Emptying the Recycle Bin…"), holdsResults: false, about: Words.Get("Windows empties the bin in one step, so it cannot be paused or stopped.")))
                emptied = await Task.Run(() => ShellOps.EmptyRecycleBin(hwnd));
            _main.Toast(Words.Get(emptied ? "Recycle Bin emptied" : "Could not empty the Recycle Bin"), kind: emptied ? NoteKind.Done : NoteKind.Problem);
            if (!emptied) return;
            using (var history = Actions.History("Cleanup")) history.Record(FileHistory.Emptied, "Recycle Bin");
            if (_done == null) return;
            _done.Recycled = 0;
            _done.Permanent = _done.Emptied = true;
            OtherStrip.Content = DoneStrip(_done);
            await ReadDrives();
            ShowState();
        }
    }
}
