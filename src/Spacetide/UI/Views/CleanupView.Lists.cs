using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;
using Spacetide.Core.Cleanup;

namespace Spacetide.UI.Views
{
    // The cleaning lists that people can turn on beside the page's own items: their rules that find something here are rows as
    // the others are, never marked by SpaceTide.  What a rule removes is listed for the question, file by file and entry by
    // entry, and exactly that goes.
    internal partial class CleanupView
    {
        /// <summary>The rows that come from cleaning lists.</summary>
        readonly List<CleanRow> _ruled = new List<CleanRow>();
        /// <summary>Rows that have files in common, and how much those hold.</summary>
        readonly List<(CleanRow[] Rows, long Bytes)> _shared = new List<(CleanRow[], long)>();
        bool _listsOpen, _listsDue;
        string _turnedOn;      // the group of a list that was just turned on, until its rows are there
        static DateTime _askedForLists;

        static bool ListsOn => WinappStore.Both.Any(Settings.Current.Uses);

        static bool IsOn(CleanRow row) => Settings.Current.Uses(row.Rule.List) && (!row.Keys || Settings.Current.CleanRegistry);

        void InitLists()
        {
            Lists.Page = this;
            Lists.Closed += () => OpenLists(false);
            Lists.ShowWanted += ShowGroup;
            Lists.Found = group =>
            {
                var rows = _ruled.Where(row => row.Group == group).ToList();
                return (rows.Count, SumOf(rows));
            };
            Lists.Changed += (more, turnedOn) =>
            {
                if (more)
                {
                    _turnedOn = turnedOn;
                    Measure(force: true, listsOnly: true);
                    return;
                }
                int gone = _ruled.RemoveAll(row => !IsOn(row));
                RulesChanged();
                Refilter();
                if (gone > 0) V.ToTop(Items, 0);     // (turning it on went to its section, which is at the end)
            };
        }

        void ListsButton_Click(object sender, RoutedEventArgs e) => OpenLists(!_listsOpen);

        /// <summary>Takes the list to a group: unfolded, and with its heading on top.</summary>
        void ShowGroup(string group)
        {
            if (_ruled.Any(row => row.Group == group)) GoTo(_headings[group]);
        }

        void GoTo(CleanRow heading)
        {
            if (!Panes.SideShown) OpenLists(false);     // (it lies over the list)
            if (_filter.Text.Length > 0) _filter.Clear();
            heading.Folded = false;
            Refilter();
            if (Items.Items.IndexOf(heading) is not (>= 0 and int at)) return;   // (all of it is clean already)
            Items.SelectedItem = heading;
            V.ToTop(Items, at);
        }

        void OpenLists(bool open)
        {
            _listsOpen = open;
            if (open)
            {
                // (they stand where the folders of an item, a result and the details would)
                _result = null;
                Folders.Stop();
                Unchoose();
            }
            ShowSide();
        }

        /// <summary>What was chosen may be there no more.</summary>
        void RulesChanged()
        {
            if (_chosen?.Rule != null && !_ruled.Contains(_chosen)) Unchoose();
            for (int i = _shared.Count - 1; i >= 0; i--)
            {
                var left = Array.FindAll(_shared[i].Rows, row => row.Rule == null || _ruled.Contains(row));
                if (left.Length < 2) _shared.RemoveAt(i);
                else _shared[i] = (left, _shared[i].Bytes);
            }
        }

        void Share(List<(CleanupItem[] Items, long Bytes)> same, Dictionary<CleanupItem, CleanRow> rowOf)
        {
            foreach (var row in _rows.Concat(_ruled)) rowOf[row.Item] = row;
            foreach (var (items, bytes) in same) _shared.Add((items.Where(rowOf.ContainsKey).Select(item => rowOf[item]).ToArray(), bytes));
        }

        /// <summary>What the sizes of these count too often: a file that several of them name can go only once.</summary>
        long Twice(Func<CleanRow, bool> these)
        {
            long twice = 0;
            foreach (var (rows, bytes) in _shared) twice += Math.Max(0, rows.Count(these) - 1) * bytes;
            return twice;
        }

        /// <summary>What these come to together.</summary>
        long SumOf(ICollection<CleanRow> rows, bool marked = false) =>
            rows.Sum(row => Math.Max(0, marked ? row.MarkedBytes : row.Bytes)) - (_shared.Count == 0 ? 0 : Twice(new HashSet<CleanRow>(rows).Contains));

        /// <summary>These, and the rows that have files in common with them: what is gone from one is gone from the other.</summary>
        List<CleanRow> WithShared(IEnumerable<CleanRow> some)
        {
            var all = new HashSet<CleanRow>(some);
            for (int before = 0; before < all.Count;)
            {
                before = all.Count;
                foreach (var (rows, _) in _shared) if (rows.Any(all.Contains)) all.UnionWith(rows);
            }
            return all.ToList();
        }

        /// <summary>What the lists that are on come to here.  A rule that was listed before keeps its row, and with it its mark.</summary>
        async Task FindRules(WorkPause pause, CancellationToken stop)
        {
            var lists = WinappStore.Both.Where(Settings.Current.Uses).ToArray();
            bool keys = Settings.Current.CleanRegistry;
            var own = _items;
            var running = new HashSet<string>();
            List<(CleanupItem[], long)> same = null;
            var found = lists.Length == 0 ? Array.Empty<WinappStore.Outcome>() : await Task.Run(() => WorkPause.Run(pause, () =>
            {
                var pc = new WinappPlaces();
                var outcomes = Array.ConvertAll(lists, list => list.Find(pc, own, files: true, keys, stop));
                foreach (var program in outcomes.SelectMany(outcome => outcome.Items).Where(item => item.BlockingName.Length > 0).GroupBy(item => item.BlockingName))
                    if (program.First().Blocked) running.Add(program.Key);
                same = SharedFiles.Among(outcomes.SelectMany(outcome => outcome.Items));
                return outcomes;
            }), stop);
            var known = new Dictionary<string, CleanRow>();
            foreach (var row in _ruled) known[row.Item.Id] = row;
            _ruled.Clear();
            _shared.Clear();
            var rowOf = new Dictionary<CleanupItem, CleanRow>();
            foreach (var item in found.SelectMany(outcome => outcome.Items))
            {
                if (known.TryGetValue(item.Id, out var row)) { row.Item.Take(item); known.Remove(item.Id); }
                else row = new CleanRow(item);
                if (!IsOn(row)) continue;     // (turned off meanwhile)
                _ruled.Add(row);
                rowOf[item] = row;
                row.Measured(running.Contains(item.BlockingName));
            }
            if (same != null) Share(same, rowOf);
            RulesChanged();
            Lists.Say(lists.Zip(found, (list, outcome) => (list, outcome)), measuring: false);
        }

        /// <summary>Once a week the lists that are on are asked for again, once the page is open.</summary>
        async void UpdateLists()
        {
#if TESTS
            if (NothingRunningForScreenshots) return;
#endif
            if (!ListsOn || !Settings.Current.UpdateCleaningLists || Settings.Disabled || DateTime.UtcNow - _askedForLists < TimeSpan.FromHours(6)) return;
            _askedForLists = DateTime.UtcNow;
            var on = WinappStore.Both.Where(Settings.Current.Uses).ToArray();
            var old = await Task.Run(() => Array.FindAll(on, list => list.Fetched is not DateTime at || Math.Abs((DateTime.Now - at).TotalDays) >= 7));
            if (old.Length > 0 && await Lists.Fetch(old)) Measure(force: true, listsOnly: true);
        }

        /// <summary>The sizes of these again.  A rule that has nothing left is no row any more.</summary>
        async Task RemeasureRules(List<CleanRow> rows)
        {
            if (rows.Count == 0) return;
            foreach (var row in rows) row.Measure(keep: false);
            var same = await Task.Run(() =>
            {
                WinappStore.Measure(rows.Where(row => !row.Keys).Select(row => row.Item).ToList(), CancellationToken.None);
                foreach (var row in rows.Where(row => row.Keys)) WinappStore.Measure(row.Item, CancellationToken.None);
                return SharedFiles.Among(rows.Select(row => row.Item));
            });
            _shared.RemoveAll(one => one.Rows.Any(rows.Contains));
            Share(same, new Dictionary<CleanupItem, CleanRow>());
            foreach (var row in rows) row.Measured(row.Blocked);
            _ruled.RemoveAll(row => row.Files == 0);
            RulesChanged();
        }

        // ---- the rule itself

        void ChosenRule_Click(object sender, RoutedEventArgs e) { if (_chosen?.Rule != null) ShowRule(_chosen); }

        void ShowRule(CleanRow row)
        {
            if (Dialogs.Confirm(_main, row.Name, row.Rule.Source, Words.Get("Copy"), cancelText: "Close", review: true)) Actions.CopyText(row.Rule.Source, _main);
        }

        // ---- a run with rules in it

        /// <summary>Lists what the rules among these come to now.  False: there is nothing left to do.</summary>
        async Task<bool> ListRules(List<Job> jobs)
        {
            if (jobs.All(job => job.Row.Rule == null)) return true;
            using (Loading.Begin(this, Words.Get("Checking what goes"), delayBar: true))
                await Task.Run(() =>
                {
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // (a file that two rules name counts once)
                    var shared = new CleanupRunner.SharedFolders(jobs.Where(job => job.Row.Rule != null && !job.Row.Keys).SelectMany(job => job.Row.Rule.Places));
                    foreach (var job in jobs)
                    {
                        if (job.Row.Rule == null) continue;
                        if (!job.Row.Keys) { job.Listed = job.Row.Rule.Files(seen, CancellationToken.None, shared); continue; }
                        foreach (var entry in job.Row.Rule.Entries) entry.Count = WinappRegistry.CountOf(entry);
                        job.Entries = job.Row.Rule.Entries.Where(entry => entry.Count > 0).ToList();
                    }
                });
            jobs.RemoveAll(job => job.Listed?.Count == 0 || job.Entries?.Count == 0);
            var keys = new RegistryRun(jobs);
            foreach (var job in jobs.Where(job => job.Entries != null)) job.Registry = keys;
            if (jobs.Count > 0) return true;
            _main.Toast(Words.Get("Nothing to clean right now"));
            return false;
        }

        /// <summary>The question about entries of the registry alone.</summary>
        bool AskKeys(List<Job> jobs, List<CleanRow> waiting)
        {
            var listed = new ListedRows(jobs);
            string about = jobs.Count == 1 ? ToolList.Count(listed.Entries, "registry entry", "registry entries")
                : string.Format(Words.Get("{0} with {1}."), ToolList.Count(jobs.Count, "item", "items"), ToolList.Count(listed.Entries, "registry entry", "registry entries"));
            var items = new ReviewTable.Items(listed.Count, i => listed[i], Words.Get(jobs.Count == 1 ? "Contents" : "Found by"), detailIsSize: false) { Summary = Words.Alone(about), PlaceTitle = Words.Get("Registry") };
            var warn = WhatListsWarn(jobs);
            if (waiting?.Count > 0) warn.Add(string.Format(Words.Get("Skipped because the app is running: {0}"), string.Join(", ", waiting.Select(row => row.Name))));
            if (warn.Count > 0) items.Warning = string.Join("\n", warn);
            return Dialogs.Confirm(_main, jobs.Count == 1 ? string.Format(Words.Get("Clean {0}?"), jobs[0].Row.Name) : Words.Get("Remove these registry entries?"),
                Words.Get("SpaceTide saves a backup of them first. Open that file to restore them.") + " " + Words.Get("This frees almost no space."),
                Words.Get("Save a backup and remove"), danger: true, review: true, items: items);
        }

        /// <summary>What the lists warn of in these rules, said once more before anything goes.  The first few of many: each is on its
        /// rule's line in the page too.</summary>
        static List<string> WhatListsWarn(List<Job> jobs)
        {
            const int Most = 3;
            var rules = jobs.Select(job => job.Row).Where(row => row.Rule?.Rule.Warning.Length > 0).ToList();
            var said = rules.Take(rules.Count == Most + 1 ? Most + 1 : Most)
                .Select(row => string.Format(Words.Get("The list warns: {0}"), row.Rule.Rule.Warning) + (jobs.Count > 1 ? " (" + row.Name + ")" : "")).ToList();
            if (rules.Count > said.Count) said.Add(Words.Sentence(string.Format(Words.Get("and {0} more"), (rules.Count - said.Count).ToString("N0"))));
            if (jobs.Count == 1 && jobs[0].Row.Rule != null && WinappList.IsPersonal(jobs[0].Row.Item)) said.Add(Words.Get("It may take sign-ins, history, settings or saved work with it."));
            return said;
        }

        /// <summary>Every place of a rule that has something to remove, and what of it goes.</summary>
        static void AddPlaces(List<ReviewTable.Row> places, WinappMatch rule)
        {
            foreach (var place in (rule.Here ?? rule.Places).Where(place => place.Files > 0).OrderByDescending(place => place.Bytes))
            {
                string what = place.Names != null ? string.Format(Words.Get("Files named {0}"), string.Join(", ", place.Names)) :
                    Words.Get(place.Folders ? "The folder and everything in it" : place.Inside ? "Files in it and in its subfolders" : "Files in it");
                places.Add(new ReviewTable.Row(place.Folder.Length > 3 ? place.Folder.TrimEnd('\\') : place.Folder, true, what, bytes: place.Bytes) { FileCount = place.Files });
            }
        }

        /// <summary>Each file that the rules of a run come to, and each entry of the registry, as rows of the question.</summary>
        sealed class ListedRows
        {
            readonly List<Job> _jobs;
            readonly int[] _starts;     // where each job's files begin
            readonly List<(Job Job, WinappRegistry.Entry Entry)> _keys = new List<(Job, WinappRegistry.Entry)>();
            readonly bool _one;
            internal readonly int Files;
            /// <summary>The keys and values that go, a key with all that is in it.</summary>
            internal int Entries => _keys.Sum(one => one.Entry.Count);
            internal int Count => Files + _keys.Count;

            internal ListedRows(List<Job> jobs)
            {
                _one = jobs.Count == 1;
                _jobs = jobs.Where(job => job.Listed != null).ToList();
                _starts = new int[_jobs.Count];
                for (int i = 0; i < _jobs.Count; Files += _jobs[i++].Listed.Count) _starts[i] = Files;
                foreach (var job in jobs.Where(job => job.Entries != null)) foreach (var entry in job.Entries) _keys.Add((job, entry));
            }

            internal ReviewTable.Row this[int i]
            {
                get
                {
                    if (i < Files)
                    {
                        int at = Array.BinarySearch(_starts, i);
                        if (at < 0) at = ~at - 1;
                        var (path, bytes) = _jobs[at].Listed[i - _starts[at]];
                        return new ReviewTable.Row(path, false, _one ? null : _jobs[at].Row.Name, bytes: bytes);
                    }
                    var (job, entry) = _keys[i - Files];
                    // (its place is none in File Explorer, so the row has no path)
                    int cut = entry.Key.LastIndexOf('\\');
                    bool whole = entry.Value == null;
                    string name = whole ? entry.Key.Substring(cut + 1) : entry.Value.Length > 0 ? entry.Value : Words.Get("(Default)");
                    return new ReviewTable.Row("", whole, !_one ? job.Row.Name : whole ? Words.Get("The key and everything in it") : Words.Get("Value"), name: name)
                        { Location = whole ? entry.Key.Substring(0, cut) : entry.Key };
                }
            }

            /// <param name="first">The rows of the question before these.</param>
            internal void AddTo(List<(string, int, int)> parts, int first)
            {
                if (Files > 0) parts.Add((Words.Get(_one ? "Files" : "Files of the lists"), first, Files));
                if (_keys.Count > 0) parts.Add((Words.Get("Registry entries"), first + Files, _keys.Count));
            }
        }

        /// <summary>The entries of the registry that a run removes.  All of them are in one backup before the first goes; without it none does.</summary>
        sealed class RegistryRun
        {
            readonly List<WinappRegistry.Entry> _entries;
            bool? _saved;

            /// <summary>The backup, once there is one.</summary>
            internal string Backup { get; private set; }

            internal RegistryRun(IEnumerable<Job> jobs) => _entries = jobs.Where(job => job.Entries != null).SelectMany(job => job.Entries).ToList();

            internal void Remove(Job job, FileHistory history, CancellationToken stop)
            {
                if (_saved == null)
                {
                    string file = WinappStore.NewBackup();
                    var gone = new HashSet<WinappRegistry.Entry>();
                    _saved = WinappRegistry.Backup(_entries, file, gone);
                    if (_saved == true && gone.Count < _entries.Count) Backup = file;
                }
                if (_saved == false)
                {
                    job.Why = Words.Get("No backup could be saved, so none of these registry entries was removed.");
                    return;
                }
                foreach (var entry in job.Entries)
                {
                    WorkPause.Point(stop);
                    stop.ThrowIfCancellationRequested();
                    if (!WinappRegistry.There(entry)) continue;     // (another rule named it too, or its program removed it)
                    int went = WinappRegistry.Remove(entry, out bool failed);
                    if (went > 0)
                    {
                        job.Removed += went;
                        history.Record(FileHistory.Unregistered, new string(entry.ToString().Select(c => char.IsControl(c) ? ' ' : c).ToArray()), went, Backup);
                    }
                    if (failed) job.Why = Words.Get("Some of its registry entries could not be removed.");
                }
            }
        }
    }
}
