using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// What a filter finds in places at every depth, for the windows that choose places and files: from the scans at hand at
    /// once, and in the folders no scan has by going through them, level by level, so that what stands near the top comes first.
    /// No scan is started for it.
    /// </summary>
    internal sealed class PlaceFinder
    {
        /// <summary>The most that is listed. Nobody looks through more by hand: the count says how many there are.</summary>
        internal const int Most = 5000;

        internal sealed class Found
        {
            internal FileTree Tree;   // null where no scan has it
            internal int Node = -1;
            internal string Path;
            internal long Size = -1, Modified;
            internal bool Folder;
            internal byte Rank;       // how well its name fits: the best is 0
            internal bool Drive;
            internal string Name { get => _name ??= ScanSet.ShortName(Path); set => _name = value; }
            string _name;
            internal long Files => Tree == null || !Folder ? -1 : Tree.Files[Node];
        }

        readonly List<(FileTree Tree, int[] Nodes)> _scans = new List<(FileTree, int[])>();
        readonly List<string> _parts = new List<string>();   // the places of those scans
        readonly NameSearch.Query _query;
        readonly NameSearch.Kind _kind;
        readonly long _min, _max;

        /// <summary>The places no scan has: they are gone through folder by folder.</summary>
        internal List<string> Unscanned { get; } = new List<string>();
        /// <summary>Everything found so far, also what is not listed.</summary>
        internal int Total { get; private set; }

        /// <summary>On the window's thread: it looks for the scans at hand.</summary>
        internal PlaceFinder(IEnumerable<string> places, NameSearch.Query query, NameSearch.Kind kind, long min = 0, long max = long.MaxValue)
        {
            (_query, _kind, _min, _max) = (query, kind, min, max);
            var nodes = new Dictionary<FileTree, List<int>>();
            void Use(string path, FileTree tree, int node)
            {
                if (!nodes.TryGetValue(tree, out var of)) nodes.Add(tree, of = new List<int>());
                of.Add(node);
                _parts.Add(path);
            }
            foreach (string place in places)
            {
                var (tree, node) = Held(place);
                if (tree != null)
                {
                    Use(place, tree, node);
                    continue;
                }
                Unscanned.Add(place);
                foreach (string part in Scans().SelectMany(scan => ScanSet.Parts(scan.Target)).Where(part => ScanSet.Contains(place, part)).OrderBy(part => part.Length).ToArray())
                    if (!_parts.Exists(known => ScanSet.Contains(known, part)) && Held(part) is { Tree: not null } inner) Use(part, inner.Tree, inner.Node);
            }
            foreach (var of in nodes) _scans.Add((of.Key, of.Value.ToArray()));
        }

        /// <summary>The scans at hand, the one on show first and then the newest.</summary>
        static IEnumerable<FileTree> Scans() =>
            new[] { AppState.I.Tree }.Concat(AppState.I.Trees.Values.OrderByDescending(tree => tree.ScannedAt)).Where(tree => tree != null && tree.LiveSession == null);

        /// <summary>The scan at hand that has this folder, and where.</summary>
        internal static (FileTree Tree, int Node) Held(string path)
        {
            foreach (var tree in Scans())
            {
                int node = tree.FindByPath(path);
                if (node >= 0 && tree.IsAlive(node) && tree.IsDir(node)) return (tree, node);
            }
            return (null, -1);
        }

        /// <summary>Lists what the scans have, then what is found in the folders no scan has, as it comes. The line under the list says
        /// how much it is and where is still looked, and has the button that ends it.</summary>
        /// <param name="show">Takes what was found: the first list, and then what comes after it.</param>
        internal async Task List(string order, bool descending, PickFoot status, TypingPace pace, Action<List<Found>, bool> show, CancellationTokenSource edit)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var found = await Task.Run(() => InScans(order, descending, edit.Token), edit.Token);
            pace.Took(clock.ElapsedMilliseconds);
            edit.Token.ThrowIfCancellationRequested();
            show(found, true);
            string Count()
            {
                bool cut = Unscanned.Count > 0 && Total >= Most;   // (with enough to list, the folders no scan has are not looked through to the end)
                return (cut ? string.Format(Words.Get("{0} and more"), Counted(_kind, Total)) : Counted(_kind, Total)) + (cut || Total > Most ? ". " + string.Format(Words.Get("Only the first {0} are listed. Type more to narrow them down."), Most.ToString("N0")) : "");
            }
            if (Unscanned.Count > 0 && Total < Most)
            {
                string places = Words.Label(string.Join("|", Unscanned));
                void Say(int folders) => status.Say(Count() + ". " + string.Format(Words.Get("Looking through {0}… {1} folders so far"), places, folders.ToString("N0")), () =>
                {
                    edit.Cancel();
                    status.Text = Words.Get("Stopped.") + " " + Count();
                });
                Say(0);
                await Task.Delay(250, edit.Token);   // (not for every letter on the way to a word)
                await Walk((more, folders) =>
                {
                    if (more.Count > 0) show(more, false);
                    Say(folders);
                }, edit.Token);
            }
            status.Text = Count();
        }

        /// <summary>"12 matching folders".</summary>
        internal static string Counted(NameSearch.Kind kind, int count) => count == 1
            ? Words.Get(Of(kind, "1 matching file", "1 matching folder", "1 matching item"))
            : string.Format(Words.Get(Of(kind, "{0} matching files", "{0} matching folders", "{0} matching items")), count.ToString("N0"));

        /// <summary>The word for what is looked for.</summary>
        internal static string Of(NameSearch.Kind kind, string files, string folders, string items) =>
            kind == NameSearch.Kind.Files ? files : kind == NameSearch.Kind.Folders ? folders : items;

        internal static string None(NameSearch.Kind kind) => Words.Get(Of(kind, "No matching files.", "No matching folders.", "No matching items."));

        /// <summary>What the scans have, in the order of a column ("name", "size", "files", "where", "changed") or the best match first.</summary>
        internal List<Found> InScans(string order, bool descending, CancellationToken token)
        {
            var found = new List<Found>();
            Total = 0;
            foreach (var (tree, places) in _scans)
            {
                var within = places.Length == 1 && places[0] == tree.Root ? null : NameSearch.FolderScope.Below(tree, places);
                var nodes = NameSearch.FindIn(tree, ToolFileSource.BySize(tree, within, _min, _max, token), _query, _kind, order == "files" ? int.MaxValue : Most, out int total, token, order switch
                {
                    "name" => NameSearch.Order.Name, "where" => NameSearch.Order.Folder, "changed" => NameSearch.Order.Changed, "size" => NameSearch.Order.Size, _ => NameSearch.Order.Best
                }, descending);
                if (order == "files") nodes = ByFiles(tree, nodes, descending).Take(Most).ToList();
                Total += total;
                foreach (int node in nodes)
                    found.Add(Ranked(new Found { Tree = tree, Node = node, Path = tree.GetPath(node), Size = tree.MetricOf(node), Modified = tree.Modified[node], Folder = tree.IsDir(node) }));
            }
            if (_scans.Count < 2) return found;
            Sort(found, order, descending);
            return found.Take(Most).ToList();
        }

        /// <summary>By how many files the folders hold.</summary>
        internal static List<int> ByFiles(FileTree tree, List<int> nodes, bool descending)
        {
            var ids = nodes.ToArray();
            Array.Sort(Array.ConvertAll(ids, id => (descending ? -1 : 1) * (tree.IsDir(id) ? tree.Files[id] : -1)), ids);
            return ids.ToList();
        }

        Found Ranked(Found found)
        {
            var name = found.Name.ToCharArray();
            found.Rank = _query.IsRegex ? (byte)3 : NameSearch.Rank(name, 0, name.Length, _query);
            return found;
        }

        internal static void Sort(List<Found> found, string order, bool descending)
        {
            var logical = Organizer.LogicalComparer.Instance;
            long Value(Found one) => order == "size" ? one.Size : order == "files" ? one.Files : order == "changed" ? one.Modified : order is "name" or "where" ? 0 : (long)(3 - one.Rank) << 56 | Math.Max(0, one.Size);
            int way = descending || order == null ? -1 : 1, named = order is "name" or "where" ? way : 1;
            found.Sort((a, b) =>
            {
                int by = way * Value(a).CompareTo(Value(b));
                if (by == 0 && order == "where") by = named * logical.Compare(FileTree.FolderOf(a.Path), FileTree.FolderOf(b.Path));
                return by != 0 ? by : named * logical.Compare(a.Name, b.Name);
            });
        }

        /// <summary>Goes through the folders no scan has. What it finds is handed over on the window's thread a few times a second,
        /// with how many folders it has been through, until all were or <see cref="Most"/> are listed.</summary>
        internal async Task Walk(Action<List<Found>, int> found, CancellationToken token)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            var fresh = new List<Found>();
            int folders = 0;
            // (each drive by itself: a slow one, or one that does not answer, holds up none of the others)
            var walks = Unscanned.GroupBy(path => path.Substring(0, 2), StringComparer.OrdinalIgnoreCase)
                .Select(drive => Task.Factory.StartNew(() => StuckCalls.Guard(stop.Token, _ => { Through(drive.ToArray()); return true; }), stop.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
            var all = Task.WhenAll(walks);
            void HandOver()
            {
                List<Found> now;
                lock (fresh)
                {
                    now = fresh.ToList();
                    fresh.Clear();
                    Total += now.Count;
                }
                found(now, folders);
            }
            bool ended;
            do
            {
                await Task.WhenAny(all, Task.Delay(150));
                token.ThrowIfCancellationRequested();
                ended = all.IsCompleted;   // (asked before: what is found while the list is shown would be missing in it)
                HandOver();
            }
            while (!ended && Total < Most);
            stop.Cancel();
            _ = all.ContinueWith(ended => ended.Exception, TaskContinuationOptions.OnlyOnFaulted);

            void Through(string[] places)
            {
#if TESTS
                if (HomeView.FakeDrives != null) places = Array.FindAll(places, place => !ScanSet.IsDriveRoot(place));   // (made-up drives: the real ones are not read)
#endif
                using var ahead = new ListAhead(stop.Token);
                var level = places.Select(path => (Path: path, Up: (ListAhead.Folder)null)).ToList();
                while (level.Count > 0)
                {
                    var folder = new ListAhead.Folder[level.Count];
                    for (int i = folder.Length - 1; i >= 0; i--) folder[i] = ahead.Add(level[i].Path, level[i].Up);
                    level.Clear();
                    foreach (var at in folder)
                    {
                        stop.Token.ThrowIfCancellationRequested();
                        var entries = ahead.Take(at);
                        at.Entries = null;
                        Interlocked.Increment(ref folders);
                        if (entries == null) continue;
                        foreach (var entry in entries)
                        {
                            if (entry.IsFolder && entry.IsHiddenSystem) continue;
                            bool fits = Fits(entry, at.Path), deeper = entry.IsFolder && !entry.IsLink;
                            if (!fits && !deeper) continue;
                            string path = FileTree.Join(at.Path, entry.Name);
                            if (IgnoredPaths.Current.Hides(path)) continue;
                            // (what a scan has inside it was found there)
                            if (deeper && !_parts.Exists(part => SamePath(part, path))) level.Add((path, at));
                            if (!fits) continue;
                            var one = Ranked(new Found { Path = path, Size = entry.IsFolder ? -1 : entry.Size, Modified = entry.Modified, Folder = entry.IsFolder });
                            lock (fresh)
                            {
                                if (Total + fresh.Count >= Most) return;
                                fresh.Add(one);
                            }
                        }
                    }
                }
            }
        }

        bool Fits(in FolderEntry entry, string folder) =>
            (_kind == NameSearch.Kind.All || entry.IsFolder == (_kind == NameSearch.Kind.Folders)) &&
            (_min == 0 && _max == long.MaxValue || !entry.IsFolder && entry.Size >= _min && entry.Size <= _max) &&
            NameSearch.Matches(entry.Name, _query, entry.Size, entry.Modified, folder, entry.IsFolder, entry.Attributes);

        internal static bool SamePath(string a, string b) => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    }
}
