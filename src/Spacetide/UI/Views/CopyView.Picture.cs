using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The large numbers and the picture beside the list: how much goes where, what room it leaves and how long it may take.
    internal partial class CopyView
    {
        /// <summary>The runs kept, the newest first: how fast the last one to a drive was says how long the next may take.</summary>
        List<CopyHistory.Entry> _runs;
        readonly Figure _amount = new Figure(""), _free = new Figure(""), _time = new Figure(Words.Get("Expected time"));
        bool _pictureDue, _drawing;
        /// <summary>Why what is chosen cannot go where it should, found when the picture was drawn; null when it can.</summary>
        string _cannot;
        /// <summary>The drive that has too little room for all of it; null where there is enough.</summary>
        string _full;

        async void SeeDrive_Click(object sender, RoutedEventArgs e)
        {
            if (_full != null) await _main.OpenLocations("explore", _full);
        }

        // Once for all that changes in one go, and never two at a time: a long list is gone through in the background.
        void PictureLater()
        {
            if (_pictureDue || !IsVisible) return;
            _pictureDue = true;
            if (!_drawing) Dispatcher.BeginInvoke(new Action(ShowPicture), DispatcherPriority.Loaded);
        }

        async void ShowPicture()
        {
            _pictureDue = false;
            if (_stop != null || Picked.Filtering) return;   // (a filter at work says when it is done)
            if (Picked.Outcome != null) { ShowDone(); return; }
            string target = Here ? "" : To.Text.Trim();
            var drive = target.Length == 0 ? null : _drives.Of(target);
            var shown = Picked.ThereNumbers;
            var runs = _runs;
            var ask = new Ask
            {
                Items = Picked.Items, Sum = Picked.BatchSum, Shown = shown, Tree = AppState.I.Tree?.LiveSession == null ? AppState.I.Tree : null,
                Chosen = Picked.Chosen ? Picked.BatchNumbers : null, Target = target, Root = drive?.Root, Move = Moving,
                Sort = ReviewMove ? SortBy : "none", Reviewed = ReviewMove, Numbered = !Moving && Clash == CopyClash.KeepBoth, Runs = runs,
            };
            // (a long list is gone through in a moment: until then the picture does not say that it is empty)
            string hint = Picked.Total > 0 ? "" : Words.Get("The items you add appear here. The more space an item takes, the larger it is drawn.");
            if (hint != Route.Hint)
            {
                Route.Hint = hint;
                Route.InvalidateVisual();
            }
            _drawing = true;
            Way way;
            try { way = await Task.Run(() => Work(ask)); }
            finally { _drawing = false; }
            if (_main.IsClosed) return;
            // A newer selection or a cleared list can finish before this drawing.
            if (_pictureDue || ask.Items != Picked.Items) { _pictureDue = false; PictureLater(); return; }
            if (_runs == runs) _runs = ask.Runs;   // (not when a run has ended meanwhile)
            Show(way, ask, drive);
        }

        /// <summary>Only the drive summary below the results remains after a run.</summary>
        void ShowDone()
        {
            Figures.Visibility = Visibility.Collapsed;
            OfferFolders(null);
            ToolList.ShowAfter(Now, _drives.Of(_target), _undo != null, Picked.Outcome.Lasting);
        }

        /// <summary>What the picture is made from, taken on the page's own thread.</summary>
        sealed class Ask
        {
            internal PickedItems Items;
            internal PickedSum Sum;
            internal int[] Shown;
            /// <summary>The numbers chosen among them; null for all.</summary>
            internal int[] Chosen;
            internal FileTree Tree;
            internal string Target, Root, Sort;
            internal bool Move, Reviewed, Numbered;
            internal List<CopyHistory.Entry> Runs;
        }

        /// <summary>What was worked out: both sides, the bands between them, and what of it needs room on the other drive.</summary>
        sealed class Way
        {
            internal List<RoutePicture.Box> Left, Right;
            internal List<(int, int, long)> Bands;
            internal string From;
            internal long Arrives, ArrivingFiles;
            /// <summary>Some of what arrives has no known size.</summary>
            internal bool AtLeast;
            /// <summary>Why it cannot start; null when it can.</summary>
            internal string Cannot;
            internal CopyHistory.Entry Last;
            internal double Each;   // seconds: far less than the millisecond a TimeSpan is made of
        }

        /// <summary>Files taken together: those of one folder, or those that go into one.</summary>
        sealed class Pile
        {
            const int Most = 80;   // parts drawn of one
            internal string Name = "", Path;
            internal long Bytes;
            internal int Count, Unknown, Last;
            internal bool Lit;
            long[] _sizes = Array.Empty<long>();   // the largest of them
            int _kept, _least;
            internal readonly long[] Kinds = new long[(int)FileCategory.Folder + 1];

            internal void Add(long bytes, FileCategory kind, int count = 1)
            {
                Bytes += Math.Max(0, bytes);
                Count += count;
                if (bytes < 0) Unknown++;
                Kinds[(int)kind] += Math.Max(1, bytes);
            }

            internal void Part(long bytes)
            {
                if (bytes <= 0) return;
                if (_kept < Most)
                {
                    if (_kept == _sizes.Length) Array.Resize(ref _sizes, Math.Max(4, _kept * 2));
                    if (_kept == 0 || bytes < _sizes[_least]) _least = _kept;
                    _sizes[_kept++] = bytes;
                }
                else if (bytes > _sizes[_least])
                {
                    _sizes[_least] = bytes;
                    for (int i = 0; i < _kept; i++) if (_sizes[i] < _sizes[_least]) _least = i;
                }
            }

            internal void Add(Pile other)
            {
                Bytes += other.Bytes;
                Count += other.Count;
                Unknown += other.Unknown;
                Lit |= other.Lit;
                for (int i = 0; i < other._kept; i++) Part(other._sizes[i]);
                for (int k = 0; k < Kinds.Length; k++) Kinds[k] += other.Kinds[k];
            }

            internal RoutePicture.Box Box(string note, int place) => new RoutePicture.Box
            {
                Name = Name, Path = Path, Bytes = Bytes, Unknown = Unknown > 0 && Bytes == 0, Note = note, Place = place, Dim = !Lit, Kind = (FileCategory)Array.IndexOf(Kinds, Kinds.Max()),
                Parts = _sizes.Take(_kept).OrderByDescending(size => size).ToArray(),
            };
        }

        /// <summary>What is in a folder, as far as the picture draws it: the sizes of what is directly in it, and how much
        /// was last changed in which month, of which kind.  Gone through once for each folder.</summary>
        internal sealed class Mix
        {
            internal readonly List<long> Sizes = new List<long>();
            internal readonly List<(int Month, FileCategory Kind, long Bytes, int Count)> Parts = new List<(int, FileCategory, long, int)>();

            internal Mix(FileTree tree, int folder)
            {
                for (int k = tree.ChildStart[folder], end = k + tree.ChildCount[folder]; k < end; k++) Sizes.Add(tree.Size[tree.ChildList[k]]);
                var months = new Dictionary<int, (long[] Bytes, int[] Count)>();
                var last = new Month();
                (long[] Bytes, int[] Count) into = default;
                int month = -1;
                var open = new Stack<int>();
                open.Push(folder);
                while (open.Count > 0)
                {
                    folder = open.Pop();
                    for (int k = tree.ChildStart[folder], end = k + tree.ChildCount[folder]; k < end; k++)
                    {
                        int n = tree.ChildList[k];
                        if (tree.IsDir(n)) { open.Push(n); continue; }
                        int now = last.Of(tree.Modified[n]);
                        if (now != month && !months.TryGetValue(month = now, out into))
                            months[now] = into = (new long[(int)FileCategory.Folder + 1], new int[(int)FileCategory.Folder + 1]);
                        int kind = (int)FileTypes.Of(tree, n);
                        into.Bytes[kind] += tree.Size[n];
                        into.Count[kind]++;
                    }
                }
                foreach (var one in months)
                    for (int kind = 0; kind < one.Value.Count.Length; kind++)
                        if (one.Value.Count[kind] > 0) Parts.Add((one.Key, (FileCategory)kind, one.Value.Bytes[kind], one.Value.Count[kind]));
            }
        }

        /// <summary>The month of a file's date, 202612; most files are of the same one as the file before.</summary>
        struct Month
        {
            long _from, _to;
            int _month;

            internal int Of(long time)
            {
                if (time >= _from && time < _to) return _month;
                if (!Organizer.HasFileDate(time)) return 0;
                var day = Format.FromFileTime(time);
                var first = new DateTime(day.Year, day.Month, 1, 0, 0, 0, DateTimeKind.Local);
                _month = day.Year * 100 + day.Month;
                try { (_from, _to) = (first.ToFileTimeUtc(), first.AddMonths(1).ToFileTimeUtc()); }
                catch (ArgumentOutOfRangeException) { _from = _to = 0; }
                return _month;
            }
        }

        /// <summary>Each item by itself up to this many; more of them by the folders they are in.</summary>
        const int EachAlone = 12;

        /// <summary>A stretch of the list, gone through: in a long one several at once.</summary>
        sealed class Stretch
        {
            internal readonly List<Pile> Piles = new List<Pile>();
            internal readonly Dictionary<int, Pile> Into = new Dictionary<int, Pile>();
            internal readonly Dictionary<(int Pile, int Group), long> Bands = new Dictionary<(int, int), long>();
            internal readonly HashSet<string> Roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal long Arrives, Files;
            internal bool AtLeast;
            internal string Cannot;
        }

        /// <summary>The folders the items of a longer list are in: what they have in common, and each of them while they are few.</summary>
        sealed class Folders
        {
            /// <summary>Without a \ at its end; empty for folders on several drives.</summary>
            string _common;
            HashSet<string> _few = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            /// <summary>The paths of a scan's folders, each made once.</summary>
            internal readonly Dictionary<int, string> Paths = new Dictionary<int, string>();

            /// <summary>What each found in its stretch of the list is told to all of them.</summary>
            internal static void Join(Folders[] parts)
            {
                string common = Organizer.CommonFolder(parts.Select(part => part._common)) ?? "";
                var few = parts[0]._few;
                foreach (var part in parts)
                {
                    if (few.Count <= EachAlone) few.UnionWith(part._few);
                    (part._common, part._few) = (common, few);
                }
            }

            internal Folders(Ask ask, int from, int to)
            {
                var items = ask.Items;
                var scan = items as ScanFiles;
                int last = -1;
                for (int k = from; k < to; k++)
                {
                    int i = ask.Shown[k], node = scan?.Node(i) ?? -1;
                    if (node < 0) { string path = items[i].Path; See(path, Math.Max(0, path.LastIndexOf('\\'))); }
                    else if (scan.Tree.Parent[node] is int parent && parent != last && !Paths.ContainsKey(last = parent))
                    {
                        string folder = Paths[parent] = items.Folder(i).TrimEnd('\\');
                        See(folder, folder.Length);
                    }
                }
            }

            void See(string path, int cut)
            {
                if (_common == null) _common = path.Substring(0, cut);
                else if (_common.Length > 0 && (cut < _common.Length || !PathScope.IsUnder(path, _common)))
                    _common = Organizer.CommonFolder(new[] { _common, path.Substring(0, cut) }) ?? "";
                if (_few.Count <= EachAlone) _few.Add(path.Substring(0, cut));
            }

            /// <summary>What the picture calls the folder that is so much of a path, by itself or with others beside it: the part that tells
            /// it apart; of folders on several drives the drive, once they are too many to name each.</summary>
            internal string Name(string path, int cut)
            {
                if (_common.Length == 0) return _few.Count <= EachAlone ? path.Substring(0, cut) : RootOf(path).TrimEnd('\\');
                int start = _common.Length + 1;
                if (cut < start) return FileTree.NameIn(_common) is { Length: > 0 } name ? name : _common;
                int end = path.IndexOf('\\', start, cut - start);
                return path.Substring(start, (end < 0 ? cut : end) - start);
            }
        }

        static Stretch Through(Ask ask, bool[] chosen, Folders folders, int from, int to)
        {
            var found = new Stretch();
            var items = ask.Items;
            var shown = ask.Shown;
            var scan = items as ScanFiles;
            bool alone = folders == null, sorts = ask.Sort != "none" && ask.Sort != "custom";
            string target = ask.Target.TrimEnd('\\');
            var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var byNode = new Dictionary<int, (int Pile, bool Stays)>();
            var month = new Month();
            // (files of one folder often follow each other: only the first asks for it)
            string before = null, root = null;
            int cutBefore = -1;
            bool rootStays = false;
            (int Pile, bool Stays) ofPath = default, ofNode = default;
            int parentBefore = -1, checkedParent = -1;
            for (int k = from; k < to; k++)
            {
                int i = shown[k], node = scan?.Node(i) ?? -1, inTree = -1;
                bool lit = chosen == null || chosen[i];
                var item = node < 0 ? items[i] : null;
                var kind = node >= 0 ? FileTypes.Of(scan.Tree, node) : QueueRow.KindOf(item, ask.Tree, out inTree);
                long bytes = items.Bytes(i);
                Mix mix = (alone || sorts) && item is Item { IsFolder: true } picked ? inTree >= 0 ? picked.MixIn(ask.Tree, inTree) : picked.Mix : null;
                var at = ofNode;
                if (alone)
                {
                    string path = items.Path(i);
                    at = (found.Piles.Count, Stays(path));
                    found.Piles.Add(new Pile { Name = items.Name(i), Path = path });
                }
                else if (node >= 0)
                {
                    int parent = scan.Tree.Parent[node];
                    if (parent != parentBefore && !byNode.TryGetValue(parentBefore = parent, out ofNode))
                    {
                        string folder = folders.Paths[parent];
                        byNode[parent] = ofNode = (PileOf(folder, folder.Length), Stays(folder + "\\"));
                    }
                    at = ofNode;
                }
                else
                {
                    string path = item.Path;
                    int cut = Math.Max(0, path.LastIndexOf('\\'));
                    if (cut != cutBefore || string.CompareOrdinal(path, 0, before, 0, cut) != 0) ofPath = (PileOf(path, cut), Stays(path));
                    (before, cutBefore, at) = (path, cut, ofPath);
                }
                if (ask.Move && lit && found.Cannot == null)
                {
                    if (item != null || alone)
                    {
                        if (Wsl.ReadOnly(item?.Path ?? items.Path(i))) found.Cannot = Words.Get(Wsl.ReadOnlyNote);
                    }
                    else if (parentBefore != checkedParent && Wsl.ReadOnly(folders.Paths[checkedParent = parentBefore]))
                        found.Cannot = Words.Get(Wsl.ReadOnlyNote);
                }
                if (item != null && lit && !ask.Reviewed && target.Length > 0 && found.Cannot == null)
                {
                    bool here = item.Path.LastIndexOf('\\') == target.Length && item.Path.StartsWith(target, StringComparison.OrdinalIgnoreCase);
                    found.Cannot = item.IsFolder && PathScope.IsUnder(ask.Target, item.Path) ? string.Format(Words.Get("The destination is inside “{0}”"), item.Name) :
                        here && !ask.Numbered ? string.Format(Words.Get("An item named “{0}” already exists"), item.Name) : null;
                }
                int p = at.Pile;
                var pile = found.Piles[p];
                pile.Add(bytes, kind);
                pile.Last = i;
                pile.Lit |= lit;
                if (!alone || mix == null) pile.Part(bytes);
                else foreach (long size in mix.Sizes) pile.Part(size);
                if (!lit) continue;
                if (!at.Stays)
                {
                    found.Arrives += Math.Max(0, bytes);
                    found.Files += Math.Max(0, items.Files(i));
                    found.AtLeast |= bytes < 0;
                }
                if (!sorts) continue;
                if (mix != null) foreach (var part in mix.Parts) Sort(part.Bytes, part.Month, part.Kind, part.Count);
                else if (item?.IsFolder != true) Sort(bytes, ask.Sort == "kind" ? 0 : month.Of(node >= 0 ? scan.Tree.Modified[node] : item.Modified), kind, 1);

                void Sort(long size, int when, FileCategory of, int count)
                {
                    int group = ask.Sort == "kind" ? (int)of : ask.Sort == "year" ? when / 100 : when;
                    if (!found.Into.TryGetValue(group, out var into)) found.Into[group] = into = new Pile { Lit = true };
                    into.Add(size, of, count);
                    found.Bands.TryGetValue((p, group), out long there);
                    found.Bands[(p, group)] = there + size;
                }
            }
            return found;

            int PileOf(string path, int cut)
            {
                string name = folders.Name(path, cut);
                if (!byName.TryGetValue(name, out int pile))
                {
                    byName[name] = pile = found.Piles.Count;
                    found.Piles.Add(new Pile { Name = name });
                }
                return pile;
            }

            // (within one drive a move takes no room)
            bool Stays(string path)
            {
                if (root?.Length > 0 && path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return rootStays;
                root = RootOf(path);
                if (root.Length > 0) found.Roots.Add(root);
                return rootStays = ask.Move && ask.Root != null && string.Equals(root, ask.Root, StringComparison.OrdinalIgnoreCase);
            }
        }

        static Way Work(Ask ask)
        {
            var shown = ask.Shown;
            var way = new Way();
            bool[] chosen = null;
            if (ask.Chosen != null)
            {
                chosen = new bool[ask.Items.Count];
                foreach (int i in ask.Chosen) chosen[i] = true;
            }
            int parts = shown.Length < QueueList.Many ? 1 : Environment.ProcessorCount;
            int From(int n) => (int)((long)shown.Length * n / parts);
            void Each(Action<int> part) { if (parts == 1) part(0); else Parallel.For(0, parts, part); }
            // folders of one folder stand together under the name that tells them apart
            bool alone = shown.Length <= EachAlone;
            var folders = new Folders[parts];
            if (!alone)
            {
                Each(n => folders[n] = new Folders(ask, From(n), From(n + 1)));
                Folders.Join(folders);
            }
            var through = new Stretch[parts];
            Each(n => through[n] = Through(ask, chosen, folders[n], From(n), From(n + 1)));

            var piles = new List<Pile>();
            var named = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var into = new SortedDictionary<int, Pile>();
            var bands = new Dictionary<(int Pile, int Group), long>();
            var roots = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var one in through)
            {
                var number = new int[one.Piles.Count];
                for (int k = 0; k < number.Length; k++)
                {
                    var pile = one.Piles[k];
                    if (!alone && named.TryGetValue(pile.Name, out number[k])) { piles[number[k]].Add(pile); continue; }
                    number[k] = named[pile.Name] = piles.Count;
                    piles.Add(pile);
                }
                foreach (var band in one.Bands)
                {
                    var key = (number[band.Key.Pile], band.Key.Group);
                    bands.TryGetValue(key, out long there);
                    bands[key] = there + band.Value;
                }
                foreach (var group in one.Into)
                    if (into.TryGetValue(group.Key, out var there)) there.Add(group.Value); else into[group.Key] = group.Value;
                roots.UnionWith(one.Roots);
                way.Arrives += one.Arrives;
                way.ArrivingFiles += one.Files;
                way.AtLeast |= one.AtLeast;
                way.Cannot ??= one.Cannot;
            }

            // (what is the only one from its folder is called by its own name)
            if (!alone) foreach (var pile in piles) if (pile.Count == 1) (pile.Name, pile.Path) = (ask.Items.Name(pile.Last), ask.Items.Path(pile.Last));
            // (what nobody knows the size of stands last)
            var order = Enumerable.Range(0, piles.Count).OrderByDescending(k => piles[k].Bytes).ThenBy(k => piles[k].Unknown > 0).ToArray();
            var place = new int[piles.Count];
            for (int k = 0; k < order.Length; k++) place[order[k]] = k;
            way.Left = order.Select((k, i) => piles[k].Box(Amount(piles[k]), i)).ToList();

            if (into.Count > 0)
            {
                foreach (var group in into)
                    group.Value.Name = ask.Sort == "kind" ? FileTypes.ShortName((FileCategory)group.Key) : group.Key == 0 ? Words.Get("No date") :
                        ask.Sort == "year" ? group.Key.ToString() : group.Key / 100 + "\\" + (group.Key % 100).ToString("00");
                var keys = into.Keys.ToList();
                way.Right = into.Values.Select((to, i) => to.Box(Format.Bytes(to.Bytes) + ", " + ToolList.Count(to.Count, "file", "files"), i)).ToList();
                way.Bands = bands.Select(band => (place[band.Key.Pile], keys.IndexOf(band.Key.Group), band.Value)).OrderBy(band => band).ToList();
            }
            else if (piles.Count > 0)
            {
                // all of it into one folder: what the picture shows while the drive is not known
                var one = new Pile { Name = ask.Target.Length > 3 ? FileTree.NameIn(ask.Target.TrimEnd('\\')) : ask.Target, Lit = true };
                way.Bands = new List<(int, int, long)>();
                for (int k = 0; k < order.Length; k++)
                    if (piles[order[k]].Lit) { one.Add(piles[order[k]]); way.Bands.Add((k, 0, piles[order[k]].Bytes)); }
                way.Right = new List<RoutePicture.Box> { one.Box(Amount(one), 0) };
            }
            way.From = roots.Count == 1 ? roots.First() : string.Join(", ", roots.Select(root => root.TrimEnd('\\')));

            string Amount(Pile pile) => pile.Unknown == 0 ? Format.Bytes(pile.Bytes) : pile.Bytes == 0 ? "" : string.Format(Words.Get("{0} and more"), Format.Bytes(pile.Bytes));

#if TESTS
            ask.Runs ??= _sampleRuns;
#endif
            ask.Runs ??= CopyHistory.Read();
            if (ask.Root == null || way.Arrives == 0) return way;
            // How fast large files went there last, and what each file cost beside its bytes in a run of small ones. (A small run
            // of large files says nothing: most of its time is not copying.)
            bool There(CopyHistory.Entry run) => run.Timed && run.Took.TotalSeconds > 0.2 && string.Equals(RootOf(run.Target), ask.Root, StringComparison.OrdinalIgnoreCase);
            const long small = 256 << 10;
            way.Last = ask.Runs.Find(run => run.Bytes > 64 << 20 && run.Bytes / Math.Max(1, run.Files) > small && There(run)) ?? ask.Runs.Find(run => run.Bytes > 64 << 20 && There(run));
            if (way.Last == null) return way;
            var many = ask.Runs.Find(run => run.Files >= 500 && run.Bytes / run.Files <= small && There(run));
            double beside = many == null || many == way.Last ? 0 : many.Took.TotalSeconds - many.Bytes / Speed(way.Last);
            way.Each = beside > 0 ? beside / many.Files : LeastPerFile;
            return way;
        }

        /// <summary>What a file costs at least beside its bytes, in seconds, where no run of small files says it: making and naming it.</summary>
        const double LeastPerFile = 0.0001;

        static double Speed(CopyHistory.Entry run) => run.Bytes / run.Took.TotalSeconds;

        internal static string RootOf(string path)
        {
            if (path.Length > 2 && path[1] == ':' && path[2] == '\\') return path.Substring(0, 3);
            try { return System.IO.Path.GetPathRoot(path) ?? ""; }
            catch (ArgumentException) { return ""; }
        }

        void Show(Way way, Ask ask, VolumeInfo drive)
        {
            var sum = ask.Sum;
            bool any = sum.Count > 0;
            Figures.Visibility = Picked.Total > 0 ? Visibility.Visible : Visibility.Collapsed;
            _amount.Caption = Words.Get(ask.Move ? "To move" : "To copy");
            string unknown = Words.Get(Picked.Counting ? "Counting…" : "Size not known yet"), batch = ToolList.Items(sum.Count, sum.Folders);
            if (!any) _amount.ShowNone();
            else _amount.Show(sum.Size.Length == 0 ? batch : sum.Size, sum.Size.Length == 0 ? unknown : batch + (sum.Folders > 0 && sum.Files > 0 ? ", " + ToolList.Count(sum.Files, "file", "files") : ""));
            var lit = way.Left.Where(box => !box.Dim).Take(12).ToList();
            if (any) _amount.Picture.Parts(lit.Select(box => (double)box.Bytes).ToArray(), lit.Select(RoutePicture.Ink).ToArray());

            // what cannot work is said beside the button before it is pressed
            _cannot = Wsl.ReadOnly(ask.Target) ? Words.Get(Wsl.ReadOnlyNote) : any ? way.Cannot : null;
            Ready();
            string trouble = _cannot;
            Space.Text = "";
            _full = null;
            bool comes = any && drive != null && _cannot == null && (way.Arrives > 0 || way.AtLeast), room = comes && !way.AtLeast;
            long after = comes ? drive.FreeBytes - way.Arrives : 0;
            _free.Visibility = comes ? Visibility.Visible : Visibility.Collapsed;
            _time.Visibility = room && way.Last != null ? Visibility.Visible : Visibility.Collapsed;
            string letter = drive == null ? "" : DriveRoom.Short(drive);
            if (comes)
            {
                string now = string.Format(Words.Get("{0} free now"), Format.Bytes(drive.FreeBytes));
                if (after < 0)
                {
                    trouble = string.Format(Words.Get("{0} more room needed on {1}"), Format.Bytes(-after), letter);
                    _full = drive.Root;
                    SeeDrive.Content = string.Format(Words.Get("See what fills {0}"), letter);
                }
                if (room || after < 0)
                {
                    _free.Caption = string.Format(Words.Get(after < 0 ? "More room needed on {0}" : "Free on {0} after"), letter);
                    _free.Show(Format.Bytes(Math.Abs(after)), now, after < 0 ? "DangerText" : "Text");
                }
                else
                {
                    // (how much will be free is not known before the sizes are)
                    _free.Caption = Words.Get("Free now");
                    _free.Show(Format.Bytes(drive.FreeBytes), drive.DisplayName, "Text");
                    after = drive.FreeBytes;
                }
                _free.Picture.FreeRoom(drive.FreeBytes, after - drive.FreeBytes);
                if (way.Last != null)
                {
                    double bytes = way.Arrives / Speed(way.Last), files = way.ArrivingFiles * way.Each;
                    _time.Show(Roughly(TimeSpan.FromSeconds(bytes + files)), files > bytes && bytes + files >= 1 ? string.Format(Words.Get("most of it for {0}"), ToolList.Count(way.ArrivingFiles, "file", "files")) :
                        string.Format(Words.Get("at {0}, as your last copy to {1}"), Format.Bytes((long)(way.Arrives / Math.Max(0.001, bytes + files))) + "/s", letter));
                }
                // (beside the figures the strip need not say it again)
                if (room && after >= 0 && !Panes.SideShown)
                    Space.Text = string.Format(Words.Get("{0} {1} free now, {2} after"), letter, Format.Bytes(drive.FreeBytes), Format.Bytes(after));
            }
            if (trouble != null) Space.Text = trouble;
            Space.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, trouble != null ? "DangerText" : "Text2");
            // (how much is missing stands in the figures too: in a narrow window the strip does without it rather than cut it off)
            OneLine.SetDrop(Space, trouble != null && (_full == null || !Panes.SideShown) ? 0 : 1);
            // (it can still be started: what is there already may take no room, and the drive says so exactly once all is read)
            Go.Style = (Style)FindResource(_full == null ? "Primary" : typeof(System.Windows.Controls.Button));
            FitStrip();
            if (!Panes.SideShown) return;

            Route.From = way.From.Length == 0 ? "" : way.From.Length <= 3 ? _drives.Of(way.From)?.DisplayName ?? way.From : way.From;
            foreach (var box in way.Left)
            {
                if (box.Unknown) box.Note = unknown;
                if (box.Name.Length == 2 && box.Name[1] == ':') box.Name = _drives.Of(box.Name + "\\")?.DisplayName ?? box.Name;
            }
            Route.Left = way.Left;
            Route.Sorted = ask.Sort != "none" && ask.Sort != "custom" && way.Bands?.Count > 0 && way.Right.Count > 0;
            Route.Drive = drive;
            Route.Added = way.Arrives;
            Route.AtLeast = way.AtLeast;
            Route.Blocked = _cannot != null;
            Route.AddedNote = ToolList.Items(sum.Count, sum.Folders);
            if (ask.Target.Length == 0 && !Here)
            {
                Route.To = "";
                Route.Drive = null;
                Route.Bands = Array.Empty<(int, int, long)>();
                Route.Right = _drives.All.Select(volume => new RoutePicture.Box
                {
                    Name = volume.DisplayName, Path = volume.Root, Bytes = volume.TotalBytes, Used = volume.UsedBytes / (double)Math.Max(1, volume.TotalBytes),
                    Note = volume.Waits ? Words.Get("Reading the drive…") : string.Format(Words.Get("{0} free"), Format.Bytes(volume.FreeBytes)),
                }).ToList();
            }
            else
            {
                Route.To = Here ? Words.Alone(Words.Get("the folders they are in")) : ask.Target.Length <= 3 && drive != null ? drive.DisplayName : FileTree.NameIn(ask.Target.TrimEnd('\\'));
                Route.Right = way.Right ?? new List<RoutePicture.Box>();
                Route.Bands = way.Bands ?? new List<(int, int, long)>();
            }
            OfferFolders(Route.Sorted || Here || Wsl.ReadOnly(ask.Target) || !(ask.Target.Length > 2 && (ask.Target[1] == ':' || ask.Target.StartsWith(@"\\"))) ? null : ask.Target);
            Route.InvalidateVisual();
        }

        /// <summary>The drives the picture has no room for.</summary>
        void ShowMore(IReadOnlyList<RoutePicture.Box> drives)
        {
            var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = Route, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
            var entries = new PageMenu(menu.Items);
            foreach (var drive in drives) entries.Add(drive.Name, () => To.Text = drive.Path, "IcDrive", keys: drive.Note);
            menu.IsOpen = true;
        }

        /// <summary>The folders inside the destination, under its drive in the picture, to go deeper; null for none.</summary>
        void OfferFolders(string inside)
        {
            bool shown = Steps.Visibility == Visibility.Visible;
            Steps.Visibility = inside == null ? Visibility.Collapsed : Visibility.Visible;
            PlaceFolders();
            if (inside != null && !(shown && inside == Steps.Folder)) Steps.Show(inside, To.IsKeyboardFocusWithin);
        }

        void PlaceFolders()
        {
            Route.Folders = Steps.Visibility == Visibility.Visible;
            Steps.Height = Route.Foot;
            Steps.Width = Route.RightWide;
            Route.InvalidateVisual();
        }

        /// <summary>A time that is only expected, without a precision it does not have.</summary>
        static string Roughly(TimeSpan time) => time.TotalSeconds < 1 ? "< 1 s" : time.TotalSeconds < 60 ? Math.Ceiling(time.TotalSeconds) + " s" :
            time.TotalMinutes < 90 ? Math.Round(time.TotalMinutes) + " min" : $"{(int)time.TotalHours} h {time.Minutes} min";
    }
}
