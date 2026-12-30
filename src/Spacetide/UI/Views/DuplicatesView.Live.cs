using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Duplicates;

namespace Spacetide.UI.Views
{
    public partial class DuplicatesView
    {
        /// <summary>
        /// The search owns its groups, the window's thread those the page lists while more copies arrive.  All that came in is taken
        /// at once, so that nothing is left to come when the search is paused, and what shows it takes a tenth of the time at most.
        /// </summary>
        sealed class LiveResults
        {
            readonly ConcurrentQueue<(DupFile First, DupFile Copy)> _pending = new ConcurrentQueue<(DupFile, DupFile)>();
            readonly Dictionary<DupFile, DuplicateGroup> _sets = new Dictionary<DupFile, DuplicateGroup>();
            readonly Dictionary<DupFile, DuplicateGroup> _batch = new Dictionary<DupFile, DuplicateGroup>();
            readonly Pace _list = new Pace(), _figures = new Pace(), _map = new Pace();

            /// <summary>What the page still has to show of the finds.</summary>
            public bool Behind => !_pending.IsEmpty || _list.Waits;

            public void Found(DupFile first, DupFile copy, bool newSet, DuplicateSafety safety, FileTree tree)
            {
                if (newSet) first.ProgramFile = safety.ProgramFile(tree, first);
                copy.ProgramFile = safety.ProgramFile(tree, copy);
                _pending.Enqueue((first, copy));
            }

            /// <param name="finishing">The search has ended: the finished list is made of all sets, once.</param>
            public void Drain(DuplicatesView view, bool finishing = false)
            {
                var clock = Stopwatch.StartNew();
                while (!_pending.IsEmpty && (finishing || clock.ElapsedMilliseconds < 30))
                {
                    // Most sets fit in one batch. Build their actual lists just once.
                    for (int i = 0; i < 4096 && _pending.TryDequeue(out var pair); i++)
                    {
                        if (!_batch.TryGetValue(pair.First, out var group))
                            _batch.Add(pair.First, group = new DuplicateGroup { Size = pair.First.Size, Files = { pair.First } });
                        group.Files.Add(pair.Copy);
                    }
                    foreach (var group in _batch.Values) Add(view, group, finishing);
                    _batch.Clear();
                    _list.Waits = _figures.Waits = _map.Waits = true;
                }
                if (finishing) return;
                if (_list.Due(view.ListInUse ? 1000 : 0) && !view.ListHeld) _list.Do(view.Grow);
                if (_figures.Due()) _figures.Do(view.ShowFoundSoFar);
                if (_map.Due()) _ = _map.Do(async () =>
                {
                    view.ShowMap();
                    await view.Map.Painted();
                });
            }

            /// <summary>What was marked while the search went on, in the finished sets.  A rule is used once more: a set can have grown since.</summary>
            public void KeepMarks(IEnumerable<DuplicateGroup> finished, CopyMarks marks)
            {
                foreach (var group in finished)
                {
                    if (!group.Files.Any(f => f.Selected)) continue;
                    var kept = group.Files.Select(f => _sets.TryGetValue(f, out var set) ? set.Kept : KeepRule.None).FirstOrDefault(rule => rule != KeepRule.None);
                    if (kept == KeepRule.None || kept == KeepRule.Own || kept == KeepRule.Folder) {
                        group.Kept = kept == KeepRule.None ? KeepRule.Own : kept;
                        marks.LeaveOne(group);
                    }
                    else marks.Apply(group, kept);
                }
            }

            void Add(DuplicatesView view, DuplicateGroup added, bool finishing)
            {
                var first = added.Files[0];
                if (_sets.TryGetValue(first, out var group))
                {
                    added.Files.RemoveAt(0); // The first file is already in the earlier batch.
                    if (finishing) group.Files.AddRange(added.Files);
                    else Append(view.Marks, group, added.Files);
                    return;
                }
                _sets.Add(first, added);
                view._groups.Add(added);
                if (!finishing) view.Marks.Add(added);

                // Only a set that grew needs a callback to update the counts.
                static void Append(CopyMarks marks, DuplicateGroup to, List<DupFile> copies) =>
                    marks.Change(to, () => to.Files.AddRange(copies));
            }
        }

        /// <summary>When something that shows the finds is to be brought up to date: as often as it leaves nine tenths of the time to all else.</summary>
        sealed class Pace
        {
            readonly Stopwatch _since = Stopwatch.StartNew();
            TimeSpan _took;
            bool _at;

            public bool Waits;   // something was found since

            public bool Due(int least = 0) => Waits && !_at && _since.ElapsedMilliseconds >= (_took == default ? 0 : least) && _since.Elapsed.Ticks >= 10 * _took.Ticks;

            public void Do(Action show)
            {
                Waits = false;
                _since.Restart();
                show();
                _took = _since.Elapsed;
            }

            /// <summary>Work that goes on beside the window until it is painted.</summary>
            public async Task Do(Func<Task> show)
            {
                (Waits, _at) = (false, true);
                _since.Restart();
                try { await show(); }
                catch (OperationCanceledException) { }
                (_took, _at) = (_since.Elapsed, false);
            }
        }
    }
}
