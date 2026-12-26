using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using Spacetide.Core;
using Spacetide.Core.Duplicates;

namespace Spacetide.UI.Views
{
    public partial class DuplicatesView
    {
        // The search owns its groups. The dispatcher owns these rows and can keep selections while more copies arrive.
        sealed class LiveResults
        {
            public readonly ObservableCollection<DupRow> Rows = new ObservableCollection<DupRow>();
            readonly ConcurrentQueue<(DupFile First, DupFile Copy)> _pending = new ConcurrentQueue<(DupFile, DupFile)>();
            readonly Dictionary<DupFile, DupRow> _sets = new Dictionary<DupFile, DupRow>();
            readonly Stopwatch _sinceShown = Stopwatch.StartNew();
            TimeSpan _showing;

            public void Found(DupFile first, DupFile copy, bool newSet, DuplicateSafety safety, FileTree tree)
            {
                if (newSet) first.ProgramFile = safety.ProgramFile(tree, first);
                copy.ProgramFile = safety.ProgramFile(tree, copy);
                _pending.Enqueue((first, copy));
            }

            public void Drain(DuplicatesView view, bool finishing = false, int limit = 256)
            {
                if (_pending.IsEmpty) return;
                if (finishing) limit = int.MaxValue;
                var additions = new Dictionary<DupFile, List<DupFile>>();
                while (limit-- > 0 && _pending.TryDequeue(out var pair))
                {
                    if (!additions.TryGetValue(pair.First, out var copies)) additions[pair.First] = copies = new List<DupFile>();
                    copies.Add(pair.Copy);
                }
                var picked = view.Results.PickedCount == 1 ? view.Results.SelectedItem : null;
                foreach (var entry in additions) Add(view, entry.Key, entry.Value, finishing);
                if (finishing) return;
                if (picked != null && !ReferenceEquals(view.Results.SelectedItem, picked)) view.Results.SelectedItem = picked;
                // the numbers and the map are worked out from every set found so far: with very many no more than a tenth of the time
                if (_sinceShown.Elapsed.Ticks < 10 * _showing.Ticks) return;
                _sinceShown.Restart();
                view.ShowState();
                _showing = _sinceShown.Elapsed;
            }

            /// <summary>What was marked while the search went on, in the finished sets.  A rule is used once more: a set can have grown since.</summary>
            public void KeepMarks(IEnumerable<DuplicateGroup> finished, CopyMarks marks)
            {
                foreach (var group in finished)
                {
                    if (!group.Files.Any(f => f.Selected)) continue;
                    var kept = group.Files.Select(f => _sets.TryGetValue(f, out var set) ? set.Group.Kept : KeepRule.None).FirstOrDefault(rule => rule != KeepRule.None);
                    if (kept == KeepRule.None || kept == KeepRule.Own || kept == KeepRule.Folder) group.Kept = kept == KeepRule.None ? KeepRule.Own : kept;
                    else marks.Apply(group, kept);
                }
            }

            void Add(DuplicatesView view, DupFile first, List<DupFile> copies, bool finishing)
            {
                bool known = _sets.TryGetValue(first, out var set);
                if (!known)
                {
                    var group = new DuplicateGroup { Size = first.Size };
                    group.Files.Add(first);
                    _sets.Add(first, set = new DupRow(view, group, null));
                    view._groups.Add(group);
                }
                var g = set.Group;
                if (finishing) { g.Files.AddRange(copies); return; }   // ShowResults makes the final list once
                if (known) view.Marks.Change(g, () => g.Files.AddRange(copies));
                else
                {
                    g.Files.AddRange(copies);
                    view.Marks.Add(g);
                    Rows.Add(set);
                    Rows.Add(new DupRow(view, g, first));
                }
                int insert = Rows[Rows.Count - 1].Group == g ? Rows.Count : Rows.IndexOf(set) + 1 + g.Files.Count - copies.Count;
                foreach (var file in copies) Rows.Insert(insert++, new DupRow(view, g, file));
                set.Refresh();
            }
        }
    }
}
