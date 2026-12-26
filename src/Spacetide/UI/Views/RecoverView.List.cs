using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed class RecoveryList : RowList
    {
        internal void SelectRows(IEnumerable<RecoverRow> rows) => SetSelectedItems(rows);
    }

    // The list: every file found, in one long list.  An entry is a number (which drive, which of its records); its row is made
    // when it comes into view.
    public partial class RecoverView
    {
        const int Loose = int.MaxValue;         // in the place of the drive: entries that have rows from the start (the Recycle Bin's items, names read a moment ago)
        const int Preview = 20_000;             // names read a moment ago are listed while the list is shorter than this
        const int AtOnce = 200_000;             // entries put in order while the page waits; more are left to another thread

        LazyRows<RecoverRow> _shown = new LazyRows<RecoverRow>(0, null, null);
        Listing _listing = new Listing();
        int _listVersion;
        Task _listReaders = Task.CompletedTask;
        bool _collecting;   // what is listed is still the answer to what was asked before
        bool _updatingRows;

        sealed class Listing
        {
            internal RecoverySource[] Sources = Array.Empty<RecoverySource>();
            internal long[] Entries = Array.Empty<long>();
            internal List<RecoverRow> Loose = new List<RecoverRow>();
            internal long Largest;
            internal string Within;             // the one drive all of it is of
            internal bool Filtered;
        }

        /// <summary>What the list is to hold, read from the page's controls once, before millions of records are walked.</summary>
        sealed class Query
        {
            internal RecoverySource[] Sources;
            internal bool[] Listed;             // of these, the drives that are shown
            internal bool[] States;
            internal Func<NameSearch.Row, bool> Names;
            internal bool InFolders;           // the words ask for the folder, which is put together from the records
            internal bool Ignored;              // some places are never listed
            internal long From, Through;
            internal string Sort;
            internal bool Descending;
            internal List<RecoverRow> Loose;
            internal Func<bool> Stale;

            /// <summary>About how much work it is, in records that are only copied.</summary>
            internal long Work => Sources.Where((s, i) => Listed[i]).Sum(s => (long)s.Candidates.Count + s.Gone.Count + (s.Free?.Count ?? 0)) * (Names != null || Ignored || Sort != "when" ? 10 : 1);
        }

        static string NameOf(RecoverySource source, int key)
        {
            var files = source.Search.Files;
            return key >= 0 ? FileTree.NameIn(files.OriginalByRecord.TryGetValue(files.Record[key], out string original) ? original : files.NameOf(key))
                : key < int.MinValue / 2 ? source.Free.FileName(key - int.MinValue) : files.Journal.NameOf(-2 - key);
        }

        static long WhenOf(RecoverySource source, int key) =>
            key >= 0 ? source.Search.Files.DeletedOrModified(key) : key < int.MinValue / 2 ? source.Free.Made[key - int.MinValue] : source.Search.Files.Journal.Time[-2 - key];

        static long Entry(int source, int key) => (long)source << 32 | (uint)key;

        // ------------------------------------------------------------------ putting it together (on any thread)

        static Listing Collect(Query q)
        {
            var result = new Listing { Sources = q.Sources, Loose = q.Loose };
            var runs = new List<(int Source, int[] Keys)>();
            var found = new List<long>();
            for (int s = 0; s < q.Sources.Length; s++)
            {
                var source = q.Sources[s];
                if (!q.Listed[s] || source.Search == null) continue;
                var files = source.Candidates;
                int first = 0, last = files.Count;
                // The drive's files are newest first: a span of dates is a stretch of them.
                if (q.Through != long.MaxValue) first = NewerThan(source, q.Through);
                if (q.From != long.MinValue) last = NewerThan(source, q.From - 1);
                runs.Add((s, Passing(q, source, first, last, i => files[i])));
                var gone = source.Gone;
                runs.Add((s, Passing(q, source, 0, gone.Count, i => -2 - gone[i])));
                int free = source.Free?.Count ?? 0;
                foreach (int key in Passing(q, source, 0, free, i => int.MinValue + i)) found.Add(Entry(s, key));
            }
            if (q.Loose.Count > 0) runs.Add((Loose, ParallelSort.Positions(q.Loose.Count)));
            var dated = Merged(q, runs);
            // what has no name or folder of its own always stands last
            var all = dated;
            if (found.Count > 0)
            {
                Array.Resize(ref all, dated.Length + found.Count);
                found.CopyTo(all, dated.Length);
            }
            result.Entries = q.Sort == "when" ? all : Sorted(q, all);
            foreach (long entry in all) result.Largest = Math.Max(result.Largest, BytesOf(q.Sources, q.Loose, entry));
            return result;
        }

        static long BytesOf(RecoverySource[] sources, List<RecoverRow> loose, long entry) =>
            (int)(entry >> 32) == Loose ? loose[(int)entry].Bytes : sources[(int)(entry >> 32)].BytesOf((int)entry);

        /// <summary>How many of the drive's files are newer than that.</summary>
        static int NewerThan(RecoverySource source, long time)
        {
            var records = source.Candidates;
            var files = source.Search.Files;
            int from = 0, end = records.Count;
            while (from < end)
            {
                int middle = from + (end - from) / 2;
                if (files.DeletedOrModified(records[middle]) > time) from = middle + 1;
                else end = middle;
            }
            return from;
        }

        static int[] Passing(Query q, RecoverySource source, int first, int last, Func<int, int> keyAt)
        {
            if (last <= first) return Array.Empty<int>();
            bool Passes(int key)
            {
                if (!q.States[(int)source.StateOf(key)]) return false;
                if (key < 0) { long when = WhenOf(source, key); if (when < q.From || when > q.Through) return false; }
                if (q.Names != null && !q.Names(new NameSearch.Row { Name = NameOf(source, key), Size = source.BytesOf(key), Modified = WhenOf(source, key),
                    Folder = !q.InFolders || key < int.MinValue / 2 ? "" : FileTree.FolderOf(PathOf(source, key)) ?? "" })) return false;
                return !q.Ignored || key < int.MinValue / 2 || !IgnoredPaths.Current.Hides(PathOf(source, key));
            }
            const int Part = 8192;
            var parts = new List<int>[(last - first + Part - 1) / Part];
            void Fill(int p)
            {
                if (q.Stale?.Invoke() == true) return;
                var keys = parts[p] = new List<int>();
                for (int i = first + p * Part, end = Math.Min(last, i + Part); i < end; i++)
                {
                    int key = keyAt(i);
                    if (Passes(key)) keys.Add(key);
                }
            }
            if (parts.Length == 1 || q.Names == null && !q.Ignored) for (int p = 0; p < parts.Length; p++) Fill(p);
            else Parallel.For(0, parts.Length, Fill);
            return parts.Where(part => part != null).SelectMany(part => part).ToArray();
        }

        static string PathOf(RecoverySource source, int key)
        {
            var files = source.Search.Files;
            string path = key >= 0 ? files.PathOf(key, out int kind) : Recovery.PathOfGone(files, -2 - key, out kind);
            return kind == DeletedFiles.PathLost ? null : path;
        }

        /// <summary>Lists that are each newest first, as one: the newest first, or the oldest.</summary>
        static long[] Merged(Query q, List<(int Source, int[] Keys)> runs)
        {
            runs.RemoveAll(run => run.Keys.Length == 0);
            var all = new long[runs.Sum(run => run.Keys.Length)];
            long When(int run, int at) => runs[run].Source == Loose ? q.Loose[runs[run].Keys[at]].When : WhenOf(q.Sources[runs[run].Source], runs[run].Keys[at]);
            var next = new int[runs.Count];
            var heads = new long[runs.Count];
            for (int r = 0; r < runs.Count; r++) heads[r] = When(r, 0);
            for (int at = 0; at < all.Length; at++)
            {
                int best = -1;
                for (int r = 0; r < runs.Count; r++)
                    if (next[r] < runs[r].Keys.Length && (best < 0 || heads[r] > heads[best])) best = r;
                all[at] = Entry(runs[best].Source, runs[best].Keys[next[best]]);
                if (++next[best] < runs[best].Keys.Length) heads[best] = When(best, next[best]);
            }
            if (q.Sort == "when" && !q.Descending) Array.Reverse(all);
            return all;
        }

        static long[] Sorted(Query q, long[] entries)
        {
            long[] By<T>(Func<long, T> key, IComparer<T> order, bool parallel = false)
            {
                var keys = new T[entries.Length];
                if (parallel && entries.Length > 4096) Parallel.For(0, keys.Length, i => keys[i] = key(entries[i]));
                else for (int i = 0; i < keys.Length; i++) keys[i] = key(entries[i]);
                if (q.Stale?.Invoke() == true) return entries;
                var places = ParallelSort.ByKey(keys, order, q.Descending);
                return places == null ? entries : Array.ConvertAll(places, i => entries[i]);
            }
            T Of<T>(long entry, Func<RecoverRow, T> row, Func<RecoverySource, int, T> record) =>
                (int)(entry >> 32) == Loose ? row(q.Loose[(int)entry]) : record(q.Sources[(int)(entry >> 32)], (int)entry);
            return q.Sort switch
            {
                "size" => By(e => BytesOf(q.Sources, q.Loose, e), Comparer<long>.Default),
                "state" => By(e => (int)Of(e, row => row.State, (source, key) => source.StateOf(key)), Comparer<int>.Default),
                "folder" => By(e => Of(e, row => row.Folder, (source, key) => FileTree.FolderOf(key < int.MinValue / 2 ? null : PathOf(source, key)) ?? source.Volume.Root),
                    Core.Organize.Organizer.LogicalComparer.Instance, true),
                _ => By(e => Of(e, row => row.Name, NameOf), Core.Organize.Organizer.LogicalComparer.Instance, true),
            };
        }

        // ------------------------------------------------------------------ the rows

        RecoverRow MakeRow(Listing list, int place)
        {
            int source = (int)(list.Entries[place] >> 32), key = (int)list.Entries[place];
            var row = source == Loose ? list.Loose[key] : RowAt(list.Sources[source], key);
            (row.Place, row.Largest, row.Within) = (place, list.Largest, list.Within);
            return row;
        }

        /// <summary>The row of a record: the one that is on screen, or a new one.</summary>
        RecoverRow RowAt(RecoverySource source, int key)
        {
            if (_listedRows.TryGetValue((source, key), out var listed)) return listed;
            var row = key >= 0 ? RowOfFile(source, key) : key < int.MinValue / 2 ? RowOfFound(source, key - int.MinValue) : RowOfDeletion(source, -2 - key);
            row.Mark = MarkChanged;
            _listedRows.Add((source, key), row);
            return row;
        }

        static RecoverRow RowOf(RecoverySource source, string name, long bytes, long when)
        {
            var row = new RecoverRow { Source = source, Name = name, When = when };
            row.Size(Math.Max(0, bytes), bytes >= 0);
            return row;
        }

        static RecoverRow RowOfFile(RecoverySource source, int i)
        {
            var d = source.Search.Files;
            var o = source.ListedOutcome(i);
            var state = source.StateOf(i);
            var row = RowOf(source, NameOf(source, i), d.Size[i], d.DeletedOrModified(i));
            row.File = i;
            string why;
            row.Set(state, RecoverStates.Saved(state) && o?.Path != null ? WrittenTip(o) : o != null ? TipOf(o)
                : (why = Recovery.WhyNot(d, i)) == null ? Words.Get("The file's space is free. A check will show what can be recovered.")
                : (why = Recovery.WhyNot(d, i, true)) == null ? Words.Get("Another file uses part of its space. Reading the rest will show how much is left.")
                : string.Format(Words.Get("The drive itself no longer holds it ({0}). A check looks for a copy in restore points."), why), o?.Share ?? -1, o == null ? null : AsOf(o));
            return row;
        }

        /// <summary>A file of which only Windows' record of changes still knows: its name, where it was, when it went.</summary>
        static RecoverRow RowOfDeletion(RecoverySource source, int k)
        {
            int key = -2 - k;
            var o = source.ListedOutcome(key);
            var state = source.StateOf(key);
            var row = RowOf(source, NameOf(source, key), o?.Proof == Proof.RestorePoint ? o.Bytes : -1, WhenOf(source, key));
            row.Deletion = k;
            row.Set(state, RecoverStates.Saved(state) && o?.Path != null ? WrittenTip(o) : o != null ? TipOf(o)
                : Words.Get("The drive reused this file's record. SpaceTide can still check restore points for a copy."), -1, o == null ? null : AsOf(o));
            return row;
        }

        /// <summary>What the search of the free space found: a whole file, with no name, folder or date of its own.</summary>
        static RecoverRow RowOfFound(RecoverySource source, int k)
        {
            var free = source.Free;
            // its name and folder went with its record; what it says of itself is what there is to go by
            long made = free.Made[k];
            bool picture = FoundMeta.IsPicture(free.Type[k]), film = !picture && FoundMeta.IsFilm(free.Type[k]);
            var row = RowOf(source, free.FileName(k), free.Bytes[k], made);
            row.Found = k;
            row.WhenText = made <= 0 ? Words.Get("Unknown") : string.Format(Words.Get(picture ? "taken {0}" : film ? "recorded {0}" : "made {0}"), Words.Age(made));
            row.WhenTip = (made > 0 ? string.Format(Words.Get(picture ? "Taken {0}, by what the file itself says." : film ? "Recorded {0}, by what the file itself says."
                : "Made {0}, by what the file itself says."), RecoverRow.Moment(made)) + " " : "") + Words.Get("The deletion date is unknown.");
            row.Folder = string.Format(Words.Get("{0} (found in free space)"), source.Volume.Root);
            row.Set(source.StateOf(row.Key), Words.Get("Found in free space and read in full.") + " " +
                Words.Get(free.Proof[k] == Proof.EveryByte ? "Checksums passed for all its contents." : "It looks fine, but parts of it may belong to another file.") +
                " " + char.ToUpper(free.What[k][0]) + free.What[k].Substring(1) + ".");
            return row;
        }

        RecoverRow RowOfItem(RecoverySource source, RecycleBinList.Item item)
        {
            string path = item.Original.TrimEnd('\\');
            var row = RowOf(source, Path.GetFileName(path), item.Size, item.RecycledAt);
            row.BinItem = item;
            row.IsFolder = item.IsFolder;
            row.WhenText = item.RecycledAt > 0 ? string.Format(Words.Get("recycled {0}"), Words.Age(item.RecycledAt)) : Words.Get("Unknown");
            row.WhenTip = string.Format(Words.Get("Moved to the Recycle Bin {0}"), DeletedFiles.Day(item.RecycledAt, true));
            row.Folder = Path.GetDirectoryName(path);
            row.Mark = MarkChanged;
            row.Set(RecoverState.InBin, Words.Get("The item is in the Recycle Bin and can be restored to its original location."));
            if (_binMarks.Contains(BinKey(row))) row.Remark(true);
            return row;
        }

        // ------------------------------------------------------------------ showing it

        /// <summary>The rows of the tab on show, after the filters.</summary>
        /// <param name="live">New results came in: what was looked at stays where it is.</param>
        void Rebuild(bool live = false)
        {
            bool ready = _sources.Length > 0;
            if (!live)
            {
                ShowResultLocation();
                System.Windows.Automation.AutomationProperties.SetName(List, Words.Get(ShowBin.IsChecked == true ? "Recycle Bin" : "Deleted files"));
                SetDriveChoices();
                ReadDateFilter();
                ShowActiveFilters();
            }
            var matcher = _pendingFilter ?? Search.ReadQuery();
            _pendingFilter = null;
            int version = ++_listVersion;
            _collecting = false;
            if (!ready || _dateProblem != null || matcher.Problem != null)
            {
                _problem = _dateProblem ?? matcher.Problem;
                ShowListing(new Listing(), live);
                return;
            }
            _problem = null;
            bool bin = ShowBin.IsChecked == true;
            var names = WithKinds(matcher);
            var states = new bool[RecoverStates.Count];
            for (int state = 0; state < states.Length; state++) states[state] = Wanted((RecoverState)state);
            var query = new Query
            {
                Sources = bin ? Array.Empty<RecoverySource>() : _sources.ToArray(), States = states, Names = names, InFolders = (matcher.Asked & NameSearch.RowFacts.Path) != 0, Ignored = IgnoredPaths.Current.Active,
                From = _fromTime, Through = _throughTime, Sort = _sort.Key, Descending = _sort.Descending,
            };
            query.Listed = Array.ConvertAll(query.Sources, OnResultDrive);
            query.Loose = bin ? BinRows(names) : PreviewRows(names, states);
            bool filtered = names != null || _fromTime != long.MinValue || _throughTime != long.MaxValue || !bin && StateAll.IsChecked != true;
            if (query.Work <= AtOnce) Show(Collect(query));
            else
            {
                query.Stale = () => version != Volatile.Read(ref _listVersion);
                _collecting = true;
                var read = CollectApart();
                _listReaders = _listReaders.IsCompleted ? read : Task.WhenAll(_listReaders, read);
            }

            async Task CollectApart()
            {
                Listing list;
                using (Loading.Begin(this, Words.Get("Sorting the files"))) list = await Task.Run(() => Collect(query));
                if (version == _listVersion && !_detached) Show(list);
            }

            void Show(Listing list)
            {
                _collecting = false;
                // (a pattern that took too long says so once it was tried)
                if (matcher.Problem != null) (list, _problem) = (new Listing(), matcher.Problem);
                list.Filtered = filtered || _resultDrive != null;
                ShowListing(list, live);
            }
        }

        List<RecoverRow> BinRows(Func<NameSearch.Row, bool> names)
        {
            var rows = new List<RecoverRow>();
            foreach (var source in VisibleSources)
                foreach (var item in source.Bin.Items)
                    if (item.Present && InDateRange(item.RecycledAt) && source.Includes(item.Original) && IgnoredPaths.Current.Block(item.Original, item.IsFolder) == null &&
                        (names == null || names(new NameSearch.Row { Name = Path.GetFileName(item.Original.TrimEnd('\\')), Folder = FileTree.FolderOf(item.Original.TrimEnd('\\')), Size = item.Size, Modified = item.RecycledAt }))) rows.Add(RowOfItem(source, item));
            return rows.OrderByDescending(row => row.When).ToList();
        }

        /// <summary>The names a search reads right now, of the drives it is not done with.</summary>
        List<RecoverRow> PreviewRows(Func<NameSearch.Row, bool> names, bool[] states)
        {
            var rows = new List<RecoverRow>();
            if (_runs == null || !states[(int)RecoverState.FoundRecord] || VisibleSources.Sum(source => source.Candidates.Count) >= Preview) return rows;
            foreach (var run in _runs)
            {
                if (run.Done || !OnResultDrive(run.Source)) continue;
                foreach (var file in run.Progress.Names())
                {
                    if (!InDateRange(file.Modified) || names != null && !names(new NameSearch.Row { Name = file.Name, Folder = run.Source.Volume.Root, Size = file.Bytes, Modified = file.Modified })) continue;
                    var row = RowOf(run.Source, file.Name, file.Bytes, file.Modified);
                    row.WhenTip = file.Modified > 0 ? string.Format(Words.Get("Last changed {0}"), RecoverRow.Moment(file.Modified)) : null;
                    row.Folder = run.Source.Volume.Root;
                    row.PreviewRecord = file.Record;
                    row.Set(RecoverState.FoundRecord, Words.Get("Found in the drive's records. Its folder and recovery information are being checked."));
                    rows.Add(row);
                }
            }
            return rows.OrderByDescending(row => row.When).ToList();
        }

        void ShowListing(Listing list, bool live)
        {
            var scroll = GridColumns.ScrollOf(List);
            double row = LazyRows.RowIn(scroll, _shown.Count), was = scroll?.VerticalOffset ?? 0;
            int top = row > 0 ? (int)(was / row) : 0;
            // the rows looked at and chosen, by what they are: their places may be others now
            var anchor = live && top > 0 && top < _shown.Count ? Identity(_shown[top]) : default;
            var chosen = new HashSet<(string, int)>(List.SelectedItems.Cast<RecoverRow>().Select(Identity));
            bool first = _shown.Count == 0;
            var before = VisibleSources.Take(2).ToArray();
            list.Within = before.Length == 1 ? before[0].Volume.Root : null;
            _updatingRows = true;
            try
            {
                _listing = list;
                _listedRows.Clear();
                _shown = new LazyRows<RecoverRow>(list.Entries.Length, place => MakeRow(list, place), row => row.Place);
                List.ItemsSource = _shown;
                int at = -1;
                var kept = new List<RecoverRow>();
                for (int i = 0; i < list.Entries.Length && (chosen.Count > 0 && kept.Count < chosen.Count || anchor.Drive != null && at < 0); i++)
                {
                    var id = Identity(list, list.Entries[i]);
                    if (anchor.Drive != null && id == anchor) at = i;
                    if (chosen.Contains(id)) kept.Add(_shown[i]);
                }
                if (kept.Count > 0) List.SelectRows(kept);
                if (anchor.Drive != null) scroll?.ScrollToVerticalOffset(at >= 0 ? was + (at - top) * row : was);
            }
            finally { _updatingRows = false; }
            if (_shown.Count > 0 && (first || !live)) _columns.ContentChanged();
            FolderColumn.Header = list.Within == null ? Words.Get("Original folder") : string.Format(Words.Get("Original folder in {0}"), list.Within);
            _sort.UpdateHeaders();
            ShowEmpty();
            ShowNotice();
            UpdateBar();
        }

        // Record numbers are local to a drive. A preview and its finished row share the same identity.
        static (string Drive, int Key) Identity(RecoverRow row) => (row.Source.Volume.Root,
            row.PreviewRecord >= 0 ? row.PreviewRecord : row.File >= 0 ? row.Source.Search?.Files.Record[row.File] ?? row.File : row.BinItem.Note?.GetHashCode() ?? row.Key);

        static (string Drive, int Key) Identity(Listing list, long entry)
        {
            int at = (int)(entry >> 32), key = (int)entry;
            if (at == Loose) return Identity(list.Loose[key]);
            var source = list.Sources[at];
            return (source.Volume.Root, key >= 0 ? source.Search.Files.Record[key] : key);
        }

        /// <summary>What stands in the place of an empty list: what to do, or why there is nothing.</summary>
        void ShowEmpty()
        {
            EmptyNote.Visibility = _shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_shown.Count > 0) return;
            bool bin = ShowBin.IsChecked == true;
            bool unmatched = bin ? _listing.Filtered : VisibleSources.Any(s => s.Candidates.Count + s.Gone.Count + (s.Free?.Count ?? 0) > 0);
            var (title, text) =
                _sources.Length == 0 ? ("Choose where to look for deleted files", "Select a local drive or folder to see its Recycle Bin items.")
                : _dateProblem != null ? ("Check the date range", _dateProblem)
                : _problem != null ? (NoMatches.Faulty, _problem)
                : unmatched ? (NoMatches.Title, NoMatches.Help)
                : bin ? ("No Recycle Bin items in these locations", !HasSearch && _runs == null
                    ? "Choose \"Look for deleted files\" to search the drive's file records. The search is read-only."
                    : "Choose \"Permanently deleted\" to search outside the Recycle Bin.")
                : _scanStop != null && _runs?.Any(run => !run.Done && OnResultDrive(run.Source)) == true ? ("Looking for deleted files…", "Matching files appear here as the drives are read.")
                : _runs != null && !VisibleSources.Any(s => s.Search != null) ? ("No results from this search", "The drives searched say why.")
                : !HasSearch ? ("Search for permanently deleted files", MayRead ? "Choose \"Look for deleted files\" to search the drive's file records. The search is read-only."
                    : "Restart as administrator to search this drive.")
                : ("Nothing to show", "No recoverable file matched these locations.");
            EmptyTitle.Text = Words.Get(title);
            EmptyText.Text = Words.Get(text);
            ChooseBtn.Visibility = _sources.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptySign.Tag = Visuals.Icon(title == NoMatches.Title || title == NoMatches.Faulty ? "IcFilter" : bin ? "IcTrash" : "IcUndo");
        }

        /// <summary>New results came in while the list is looked at.</summary>
        void RefreshLiveRows() => Rebuild(live: true);

        internal void ExclusionsChanged()
        {
            if (_sources.Length > 0) Rebuild();
        }
    }
}
