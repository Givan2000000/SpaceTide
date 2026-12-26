using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The Rename page while names come into its list. What is added while something is added already joins it, and all of it
    // is one task: one card, in the place of the list, with one Pause and one Stop. The list changes once, when everything is
    // there; stopped, it stays what it was before the first of it.
    public partial class RenameView
    {
        /// <summary>One selection on its way into the list: how much it is, and how far.</summary>
        sealed class PreviewRead
        {
            internal volatile RenameList.ImportProgress Progress = new RenameList.ImportProgress();
            internal readonly int Selected;
            internal PreviewRead(int selected = 0) => Selected = selected;
        }

        sealed class Building
        {
            internal readonly CancellationTokenSource Stop = new CancellationTokenSource();
            internal readonly WorkPause Pause = new WorkPause();
            /// <summary>What is added, the one at work first.</summary>
            internal readonly List<PreviewRead> Parts = new List<PreviewRead>();
            /// <summary>The list as far as it is; null while nothing of it is done.</summary>
            internal RenameList List;
            internal bool Reordered, Sorted;
            internal DispatcherTimer Timer;
            internal BusyCard Card;
        }

        Building _build;
        /// <summary>The last thing that happened here is that adding was stopped.</summary>
        bool _addingStopped;

        void Build(PreviewRead part)
        {
            // (stopped, but a read of it still ends: what is added now is not stopped with it)
            if (_build?.Stop.IsCancellationRequested == true) End(_build);
            if (_build == null)
            {
                var build = _build = new Building();
                build.Timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(160) };
                build.Timer.Tick += (s, e) => ShowBuild(build);
                build.Timer.Start();
            }
            _build.Parts.Add(part);
        }

        void ShowBuild(Building build)
        {
            if (_main.IsClosed || build.Stop.IsCancellationRequested || build.Card != null && build.Pause.Paused || build.Parts.Count == 0) return;
            build.Card ??= _main.ShowBusy("rename", Words.Get("Adding items to rename"), build.Stop.Cancel, Words.Get("Stop"), holdsResults: false, pause: build.Pause, place: BuildPlace, prepares: true);
            Report(build.Card, build.Parts[0].Progress, build.Parts[0].Selected, build.Parts.Count - 1);
        }

        // One part of what is built, on another thread.
        async Task<RenameList> Work(Building build, RenameList from, Func<RenameList, CancellationToken, RenameList> work)
        {
            var ct = build.Stop.Token;
            var next = await Task.Run(() => WorkPause.Run(build.Pause, () =>
            {
                var list = work(from, ct);
                ct.ThrowIfCancellationRequested();
                return FilterIgnored(list, ct);
            }), ct);
            // Pause or Stop can arrive after the final read but before the dispatcher takes the result.
            while (build.Pause.Paused && !ct.IsCancellationRequested) await Task.Run(() => build.Pause.Wait(ct));
            return next;
        }

        /// <summary>The last of it is done: the list is what was built, or - stopped - what it was.</summary>
        void Built()
        {
            var build = _build;
            if (build == null) return;
            End(build);
            if (_main.IsClosed) return;
            if (build.Stop.IsCancellationRequested)
            {
                _addingStopped = true;
                if (!IsVisible || _done != null) _main.Toast(Words.Get("Stopped. No items were added."));
            }
            else if (build.List != null && !ReferenceEquals(build.List, _list))
            {
                if (build.Reordered) _sort.Set(null, false);
                SetList(build.List, sameFiles: false);
            }
        }

        void End(Building build)
        {
            _build = null;
            build.Timer.Stop();
            build.Card?.Dispose();
            if (build.Sorted && build.Stop.IsCancellationRequested) _sort.Set(null, false);
        }

        // The bar follows the step at work; the lines under it say which, how far it is, and what is still to come.
        static void Report(BusyCard card, RenameList.ImportProgress progress, int selected, int waiting)
        {
            int folders = Volatile.Read(ref progress.FoldersTotal), read = Volatile.Read(ref progress.FoldersRead), looked = Volatile.Read(ref progress.FoldersChecked);
            int candidates = Volatile.Read(ref progress.Candidates), prepared = Volatile.Read(ref progress.Prepared);
            double share = -1;
            var lines = new List<string>();
            int of = 0;
            void Step(string what, int done, int total)
            {
                share = (double)done / (of = total);
                lines.Add(BusyCard.Line(Words.Get(what), string.Format(Words.Get("{0} of {1}"), done.ToString("N0"), total.ToString("N0"))));
            }
            if (folders > read) Step("Folders read", read, folders);
            else if (candidates > prepared) Step("Items checked", prepared, candidates);
            else if (folders > looked) Step("Folders checked", looked, folders);
            else if (selected > 0 && folders == 0 && candidates == 0) Step("Items gathered", Volatile.Read(ref progress.Grouped), selected);
            // (every count is through: what was read is put in its place in the list)
            else if (folders + candidates > 0) lines.Add(BusyCard.Line(Words.Get("Updating the list"), "…"));
            if (selected > 0 && selected != of) lines.Add(BusyCard.Line(Words.Get("Selected items"), selected.ToString("N0")));
            if (waiting > 0) lines.Add(BusyCard.Line(Words.Get("Added since"), waiting == 1 ? Words.Get("1 more selection") : string.Format(Words.Get("{0} more selections"), waiting.ToString("N0"))));
            card.Update(null, share, string.Join("\n", lines));
        }
    }
}
