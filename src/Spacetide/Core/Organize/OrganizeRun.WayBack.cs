using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Spacetide.Core.Organize
{
    public static partial class OrganizeRun
    {
        /// <summary>
        /// How a run goes back, found out before anything is moved: which steps of later runs go back first, because they
        /// moved its items on or put others where these were, and what cannot go back, and why. Of a later run only the
        /// steps that are in the way go back; a folder that was only renamed since is followed to its new name.
        /// </summary>
        internal sealed class WayBack
        {
            internal sealed class Part
            {
                readonly WayBack _way;
                internal readonly int Run;
                internal readonly string File;
                internal readonly List<int> Lines = new List<int>();   // the last first
                internal readonly List<int> Folders = new List<int>();   // of a later run: folders without a file that have to be where they were
                /// <summary>Where the item of a line is and goes back to, when a folder around it has another name by then.</summary>
                internal readonly Dictionary<int, (string From, string To)> Elsewhere = new Dictionary<int, (string, string)>();
                /// <summary>Once it was carried out: the lines that are back.</summary>
                internal readonly HashSet<int> Back = new HashSet<int>();

                internal Part(WayBack way, int run, string file) => (_way, Run, File) = (way, run, file);

                /// <summary>The run that was asked for, not a later one.</summary>
                internal bool Own => Run == 0;

                /// <summary>Marks the lines that do not go back now (3), and puts the others where their items are.</summary>
                internal void Choose(List<string> lines, byte[] restored)
                {
                    var mine = new HashSet<int>(Lines);
                    for (int i = 1; i < lines.Count; i++)
                    {
                        if (restored[i] != 0) continue;
                        string line = lines[i];
                        if (line.StartsWith("folder\t", StringComparison.Ordinal))
                        {
                            if (_way._stay.Count == 0) continue;
                            var fields = line.Split(JournalSeparator);
                            fields[1] = _way.Where(fields[1], Run, i);
                            if (fields.Length == 9) fields[5] = _way.Where(fields[5], Run, i);
                            lines[i] = string.Join("\t", fields);
                        }
                        else if (mine.Contains(i))
                        {
                            if (Elsewhere.TryGetValue(i, out var at)) lines[i] = LineAt(line, at.From, at.To);
                        }
                        else if (IsUndoRecord(line) && (!Own || ItemPaths(line, out _, out _, out int size) && size != 0)) restored[i] = 3;   // (what cannot be read is reported)
                    }
                }
            }

            /// <summary>The latest run first, the run itself last.</summary>
            internal readonly List<Part> Parts = new List<Part>();
            /// <summary>What is still to go back of the run itself, and how many of these can.</summary>
            internal int Items, Can;
            /// <summary>"D:\Photos\a.jpg: this file no longer exists", for each item that cannot.</summary>
            internal readonly List<string> Problems = new List<string>();
            internal string File;
            internal string[] Files;   // the run itself, then the later ones, the oldest first
            internal List<Link> Links;
            readonly List<Link> _stay = new List<Link>();   // folders that keep the name or the place a later run gave them

            /// <summary>How many items go back, those of later runs too.</summary>
            internal int Steps => Parts.Sum(part => part.Lines.Count);

            internal void Stays() => _stay.AddRange(Links.Where(link => link.Folder && !link.Needed));

            // Where a path is now that was right when this line was written.
            string Where(string path, int run, int line)
            {
                foreach (var folder in _stay)
                    if ((folder.Run != run ? folder.Run > run : folder.Line > line) && Safety.Holds(folder.From, path))
                        path = folder.To + path.Substring(folder.From.Length);
                return path;
            }

            /// <summary>
            /// The folders that got their old names back with this part: what later runs did in them stays, and their records
            /// say from now on where that is, as if the folder had never had the other name.
            /// </summary>
            internal void Follow(Part part)
            {
                if (part.Back.Count == 0) return;
                List<Link> renamed = null;
                foreach (var link in Links)
                    if (link.Run == part.Run && part.Back.Contains(link.Line) && !link.Left)
                    {
                        link.Done = true;
                        if (link.Folder && !link.Whole) (renamed ??= new List<Link>()).Add(link);
                    }
                if (renamed == null) return;
                var changed = new HashSet<Link>();
                foreach (var folder in renamed.OrderByDescending(link => link.Line))
                {
                    string was = folder.To, now = folder.From;
                    string Swap(string path) => Safety.Holds(was, path) ? now + path.Substring(was.Length) : path;
                    foreach (var link in Links)
                    {
                        if (link.Done || !link.After(folder)) continue;
                        string from = Swap(link.From);
                        // (a folder around it that has another name since)
                        if (link.Folder && Safety.Holds(link.From, was)) (was, now) = (link.To + was.Substring(link.From.Length), link.To + now.Substring(link.From.Length));
                        string to = Swap(link.To);
                        if (ReferenceEquals(from, link.From) && ReferenceEquals(to, link.To)) continue;
                        (link.From, link.To) = (from, to);
                        changed.Add(link);
                    }
                }
                foreach (var later in changed.GroupBy(link => link.Run))
                {
                    var text = new StringBuilder();
                    foreach (var link in later) text.Append(Now).Append(link.Line.ToString(CultureInfo.InvariantCulture)).Append('\t')
                        .Append(LineAt(link.Kept && link.Text[0] == 'c' ? "kept" + link.Text.Substring(4) : link.Text, link.From, link.To)).Append("\r\n");
                    try
                    {
                        using var record = OpenRecord(Files[later.Key]);
                        Append(record, text.ToString());
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }   // (Undo of that run finds them gone, and says so)
                }
            }

        }

        // One line of a record: an item, and the lines that have to go back before it.
        internal sealed class Link
        {
            internal int Run, Line;
            internal string From, To, Text, Why;
            internal bool Folder, Whole, Kept, Left, Needed, Done;   // Whole: a folder moved with all in it, which has to be as it was; Left: only a folder's own line, its files have theirs
            internal int GoneWith = -1;                        // the run that moved this folder to another drive, file by file
            internal Link Root;                                // why it cannot: the step that cannot itself
            internal Link Before, On;                          // the line that brought the item where this one took it from; the one that took it on
            internal Place Here, Origin;
            internal List<Link> First;
            internal Dictionary<string, Place> Covered;
            internal Link CoveredMade;

            internal void Needs(Link other) { if (other != this) (First ??= new List<Link>(1)).Add(other); }
            internal bool After(Link other) => Run != other.Run ? Run > other.Run : Line > other.Line;
        }

        // The folders and files the records speak of, as they are after each step. A folder takes what is in it along.
        internal sealed class Place
        {
            internal Place Up;
            internal string Name;
            internal Dictionary<string, Place> In;
            internal Link Item, Made;   // Made: the run that made this folder
            internal List<Link> Left;

            /// <summary>All that is known of in this folder.</summary>
            internal IEnumerable<Place> Beneath()
            {
                var open = new Stack<Place>();
                open.Push(this);
                while (open.Count > 0)
                    if (open.Pop().In is Dictionary<string, Place> places)
                        foreach (var place in places.Values)
                        {
                            yield return place;
                            open.Push(place);
                        }
            }

            internal Place Child(string name, bool make)
            {
                if (In == null) { if (!make) return null; In = new Dictionary<string, Place>(StringComparer.OrdinalIgnoreCase); }
                if (!In.TryGetValue(name, out var child) && make) In[name] = child = new Place { Up = this, Name = name };
                return child;
            }

            internal string Path()
            {
                int length = -1;
                for (var at = this; at.Up != null; at = at.Up) length += at.Name.Length + 1;
                var text = new char[length];
                for (var at = this; at.Up != null; at = at.Up)
                {
                    length -= at.Name.Length;
                    at.Name.CopyTo(0, text, length, at.Name.Length);
                    if (length > 0) text[--length] = '\\';
                }
                return new string(text);
            }

            internal void Take(Dictionary<string, Place> children)
            {
                In = children;
                if (children != null) foreach (var child in children.Values) child.Up = this;
            }
        }

        sealed class PlaceTree
        {
            readonly Place _root = new Place();
            string _folder;
            Place _last;

            internal Place Find(string path, bool make)
            {
                int cut = path.LastIndexOf('\\');
                if (cut <= 0) return _root.Child(path, make);
                Place at;
                if (_last != null && _folder.Length == cut && string.CompareOrdinal(path, 0, _folder, 0, cut) == 0) at = _last;
                else
                {
                    at = _root;
                    for (int start = 0; at != null && start <= cut;)
                    {
                        int end = path.IndexOf('\\', start);
                        at = at.Child(path.Substring(start, end - start), make);
                        start = end + 1;
                    }
                    if (at == null) return null;
                    (_folder, _last) = (path.Substring(0, cut), at);
                }
                return at.Child(path.Substring(cut + 1), make);
            }

            /// <summary>One step as it was done, in the order of time.</summary>
            internal void Do(Link e)
            {
                var p = Find(e.From, false);
                if (e.Left)
                {
                    if (p?.Item != null)
                    {
                        p.Item.GoneWith = e.Run;
                        p.Item.Needs(e);
                    }
                    if (p?.In != null) Under(p, e, taken: true);   // (what was taken out of it before goes back into it)
                    Inside(e, e.From);
                    Inside(e, e.To);
                    Find(e.To, true).Made = e;
                    return;
                }
                Inside(e, e.From);
                Inside(e, e.To);
                if (!e.Kept && p != null)
                {
                    if (p.Item is Link before)
                    {
                        before.Needs(e);
                        (before.On, e.Before) = (e, before);
                        p.Item = null;
                    }
                    if (e.Folder && p.In != null) Under(p, e);
                }
                var o = e.Origin = p ?? Find(e.From, true);
                (o.Left ??= new List<Link>(1)).Add(e);
                var q = e.Here = Find(e.To, true);
                if (e.Folder && o != q)
                {
                    if (q.In != null) Under(q, e, taken: true);
                    (e.Covered, e.CoveredMade) = (q.In, q.Made);
                    (q.Made, o.Made) = (o.Made, null);
                    q.Take(o.In);
                    o.In = null;
                    _last = null;
                }
                q.Item = e;
            }

            /// <summary>The same step taken back.</summary>
            internal void Back(Link e)
            {
                if (e.Here.Item == e) e.Here.Item = null;
                if (e.Folder && e.Here != e.Origin)
                {
                    (e.Origin.Made, e.Here.Made) = (e.Here.Made, e.CoveredMade);
                    e.Origin.Take(e.Here.In);
                    e.Here.Take(e.Covered);
                    _last = null;
                }
                e.Origin.Left.Remove(e);
                if (e.Kept) return;
                e.Origin.Item = e.Before;
                if (e.Before != null) e.Before.Here = e.Origin;
            }

            // A folder that has to be as it was when it goes back wants out again what a later step put in, and back what one took.
            void Inside(Link e, string path)
            {
                var at = _root;
                for (int start = 0, end; at?.In != null && (end = path.IndexOf('\\', start)) >= 0; start = end + 1)
                {
                    at = at.Child(path.Substring(start, end - start), false);
                    // (also one that got another name since)
                    for (var folder = at?.Item; folder != null; folder = folder.Before)
                        if (folder.Folder && (folder.Whole || folder.GoneWith == e.Run) &&
                            (folder.First == null || folder.First[folder.First.Count - 1] != e)) folder.Needs(e);
                }
            }

            // What was in a folder went along with it. Renamed, it is only followed; but an item that was taken out of it needs its
            // old name again, and a folder moved whole has to be back before anything in it is touched.
            /// <param name="taken">The folder itself is gone: only what goes back into it waits for this step.</param>
            static void Under(Place folder, Link e, bool taken = false)
            {
                var items = new HashSet<Link>();
                var origins = new List<Link>();
                foreach (var place in folder.Beneath())
                {
                    if (place.Item != null) items.Add(place.Item);
                    if (place.Left != null) origins.AddRange(place.Left);
                }
                if (e.Whole && !taken) foreach (var link in items) link.Needs(e);
                foreach (var link in origins)
                {
                    var last = link;
                    while (last.On != null) last = last.On;
                    if (!items.Contains(last)) link.Needs(e);
                }
            }
        }

        // Paths looked for in the records. Millions of lines are passed over by their hash alone.
        sealed class Sought
        {
            internal readonly HashSet<string> Paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                Folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase), Above = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            uint[] _paths, _folders, _above;
            int _mask;

            internal void Add(string path, bool folder)
            {
                if (folder) Folders.Add(path);
                if (!Paths.Add(path)) return;
                for (int cut = path.LastIndexOf('\\'); cut > 2; cut = path.LastIndexOf('\\', cut - 1))
                    if (!Above.Add(path.Substring(0, cut))) break;
            }

            internal void Ready()
            {
                int size = 1024;
                while (size < Paths.Count) size <<= 1;   // (32 bits and more for each)
                _mask = size * 32 - 1;
                uint[] Bits(HashSet<string> of)
                {
                    var bits = new uint[size];
                    foreach (string path in of) { int at = (int)Hash(path) & _mask; bits[at >> 5] |= 1u << at; }
                    return bits;
                }
                (_paths, _folders, _above) = (Bits(Paths), Folders.Count == 0 ? null : Bits(Folders), Bits(Above));
            }

            static uint Up(char c) => c < 128 ? (uint)(c - 'a') <= 25 ? c - 32u : c : char.ToUpperInvariant(c);
            static uint Mix(uint hash) => hash ^ hash >> 15;

            static uint Hash(string path)
            {
                uint hash = 2166136261;
                foreach (char c in path) hash = (hash ^ Up(c)) * 16777619;
                return Mix(hash);
            }

            bool Has(uint[] bits, uint hash)
            {
                int at = (int)Mix(hash) & _mask;
                return (bits[at >> 5] & 1u << at) != 0;
            }

            internal bool Hits(string line, int start, int end, bool folder)
            {
                uint hash = 2166136261;
                for (int i = start; i < end; i++)
                {
                    char c = line[i];
                    if (c == '\\' && _folders != null && i > start + 2 && Has(_folders, hash) && Folders.Contains(line.Substring(start, i - start))) return true;
                    hash = (hash ^ Up(c)) * 16777619;
                }
                return Has(_paths, hash) && Paths.Contains(line.Substring(start, end - start)) ||
                    folder && Has(_above, hash) && Above.Contains(line.Substring(start, end - start));
            }
        }

        static Link ReadLink(string line, int run, int number)
        {
            bool left = false;
            string from, to;
            if (line.StartsWith("folder\t", StringComparison.Ordinal))
            {
                var parts = line.Split(JournalSeparator);
                if (parts.Length != 9) return null;
                (from, to, left) = (parts[5], parts[1], true);
            }
            else
            {
                if (!ItemPaths(line, out int f, out int t, out int size) || size == 0) return null;
                (from, to) = (line.Substring(f, t - 1 - f), line.Substring(t, size - 1 - t));
            }
            bool folder = !left && IsFolder(line);
            return new Link { Run = run, Line = number, From = from, To = to, Text = line, Left = left, Folder = folder, Whole = folder && line[0] == 't', Kept = line[0] == 'k' };
        }

        /// <summary>The lines of a record that still stand, in their order: all of them, or those that touch a place looked for.</summary>
        static List<Link> Standing(string file, int run, Sought sought, CancellationToken ct)
        {
            var links = new List<Link>();
            HashSet<int> undid = null;
            Dictionary<int, string> now = null;
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = UndoLog.Reader(stream);
            int number = 0, copy = -1;
            for (string line; (line = reader.ReadLine()) != null; number++)
            {
                if ((number & 1023) == 0) ct.ThrowIfCancellationRequested();
                if (line.Length == 0) continue;
                if (line[0] == '#')
                {
                    if (ReadNow(line, number, out int which, out string there)) (now ??= new Dictionary<int, string>())[which] = there;
                    continue;
                }
                if (line[0] == 'u' && line.StartsWith("undid\t", StringComparison.Ordinal))
                {
                    if (ReadNumber(line, 6, line.Length, out long at)) (undid ??= new HashSet<int>()).Add((int)at);
                    continue;
                }
                if (line == "retained") { if (copy == number - 1 && links.Count > 0 && links[links.Count - 1].Line == copy) links[links.Count - 1].Kept = true; continue; }
                if (line.IndexOf('<') >= 0) line = UndoLog.Read(line);   // (no name holds that sign)
                if (sought != null && line[0] != 'f')
                {
                    if (!ItemPaths(line, out int f, out int t, out int size) || size == 0) continue;
                    bool folder = IsFolder(line);
                    if (!sought.Hits(line, f, t - 1, folder) && !sought.Hits(line, t, size - 1, folder)) continue;
                }
                if (!(ReadLink(line, run, number) is Link link) || sought != null && link.Left &&
                    !sought.Hits(link.From, 0, link.From.Length, true) && !sought.Hits(link.To, 0, link.To.Length, false)) continue;
                if (line[0] == 'c') copy = number;
                links.Add(link);
            }
            if (undid != null) links.RemoveAll(link => undid.Contains(link.Line));
            if (now == null) return links;
            // A folder around these has its old name again: they are where the last such line says, whatever theirs looks like.
            links.RemoveAll(link => now.ContainsKey(link.Line));
            foreach (var place in now)
                if (undid?.Contains(place.Key) != true && ReadLink(place.Value, run, place.Key) is Link moved &&
                    (sought == null || sought.Hits(moved.From, 0, moved.From.Length, moved.Folder || moved.Left) || sought.Hits(moved.To, 0, moved.To.Length, moved.Folder))) links.Add(moved);
            links.Sort((a, b) => a.Line.CompareTo(b.Line));
            return links;
        }

        /// <summary>Finds the way back of a run. Reads only.</summary>
        /// <param name="look">Looks at every item on its drive too. Otherwise only where later runs are in the way: Undo looks at each again.</param>
        /// <param name="refused">Lines of records that did not go back just now.</param>
        internal static WayBack FindWayBack(string file, CancellationToken ct, bool look = true, HashSet<(string File, int Line)> refused = null)
        {
            var way = new WayBack { File = file, Links = new List<Link>(), Files = new[] { file } };
            if (file.EndsWith(".undone", StringComparison.OrdinalIgnoreCase)) return way;
            var own = Standing(file, 0, null, ct);
            string name = Path.GetFileName(file);
            var later = HistoryFiles().Where(other => string.CompareOrdinal(Path.GetFileName(other), name) > 0 && other.EndsWith(".log", StringComparison.OrdinalIgnoreCase)).ToList();
            later.Reverse();   // the oldest first
            var files = way.Files = new string[later.Count + 1];
            files[0] = file;
            later.CopyTo(files, 1);
            var links = own;
            if (later.Count > 0)
            {
                // Each match can lead to further places, so the records are gone through again until no place is new.
                // A folder that got another name only takes along what was in it by then, so each place is known from a step on.
                var sought = new Sought();
                var known = new Dictionary<string, (int Run, int Line)>(StringComparer.OrdinalIgnoreCase);
                bool more = true;
                void Know(string path, bool folder, Link from)
                {
                    if (folder && !sought.Folders.Contains(path)) more = true;
                    sought.Add(path, folder);
                    if (known.TryGetValue(path, out var at) && (at.Run != from.Run ? at.Run < from.Run : at.Line <= from.Line)) return;
                    known[path] = (from.Run, from.Line);
                    more = true;
                }
                foreach (var link in own)
                {
                    Know(link.From, false, link);
                    Know(link.To, link.Folder, link);
                }
                var found = new List<Link>[later.Count];
                while (more)
                {
                    more = false;
                    sought.Ready();
                    Parallel.For(0, later.Count, new ParallelOptions { CancellationToken = ct }, i =>
                    {
                        try { found[i] = Standing(later[i], i + 1, sought, ct); }
                        catch (FileNotFoundException) { found[i] = new List<Link>(); }   // (undone or cleared a moment ago)
                    });
                    foreach (var run in found)
                        foreach (var link in run)
                        {
                            Know(link.From, false, link);
                            // (a folder made at a place looked for: what was put in it is in the way too)
                            Know(link.To, link.Folder || link.Left && known.TryGetValue(link.To, out var at) && (at.Run != link.Run ? at.Run < link.Run : at.Line < link.Line), link);
                            if (!link.Folder) continue;
                            foreach (var place in known.Where(p => (p.Value.Run != link.Run ? p.Value.Run < link.Run : p.Value.Line < link.Line) && Safety.Holds(link.From, p.Key)).ToList())
                                Know(link.To + place.Key.Substring(link.From.Length), false, link);
                        }
                }
                links = new List<Link>(own);
                foreach (var run in found) links.AddRange(run);
            }

            way.Links = links;
            var places = new PlaceTree();
            foreach (var link in links) places.Do(link);
            var mine = own.Where(link => !link.Left).ToList();
            way.Items = mine.Count;

            // An item goes back only to a free name: what a later step put there goes first.
            var needed = new List<Link>();
            var open = new Stack<Link>();
            void Need(Link link)
            {
                open.Push(link);
                while (open.Count > 0)
                {
                    var next = open.Pop();
                    if (next.Needed) continue;
                    next.Needed = true;
                    needed.Add(next);
                    if (next.First != null) foreach (var first in next.First) open.Push(first);
                }
            }
            foreach (var link in mine) Need(link);
            for (int i = 0; i < needed.Count; i++)
            {
                var link = needed[i];
                if (link.Kept || link.Left) continue;
                Clear(link, link.Origin);
                if (link.Folder && link.On == null && link.GoneWith < 0 && link.Here.In != null && GetFileAttributesW(Organizer.Long(link.Here.Path())) == uint.MaxValue)
                    // Gone since all in it was moved out: it is made again when that goes back.
                    foreach (var place in link.Here.Beneath())
                        if (place.Left != null)
                            foreach (var other in place.Left)
                                if (!other.Kept && other.After(link)) { link.GoneWith = other.Run; link.Needs(other); Need(other); }
                foreach (var other in link.Origin.Left)
                    if (other != link && other.Needed && !other.Kept)
                        if (other.After(link)) Wait(link, other);
                        else Wait(other, link);
            }
            // What a later run put there, or the folder it made there with what it put in.
            void Clear(Link link, Place place)
            {
                if (place.Item == link) return;
                if (place.Item?.After(link) == true) { link.Needs(place.Item); Need(place.Item); return; }
                if (place.Made?.After(link) != true) return;
                link.Needs(place.Made);
                Need(place.Made);
                if (place.In != null) foreach (var child in place.In.Values) Clear(link, child);
            }
            // Another item goes back to the same name on the way: it has to be gone from there again.
            void Wait(Link link, Link other)
            {
                if (other.Before == null) link.Why ??= link.From + ": its old name is now taken";
                else if (other.Before != link && other.Before.After(link)) { link.Needs(other.Before); Need(other.Before); }
            }

            var drives = new int[26];   // 0: not asked yet, 1: there, 2: not connected
            bool IsThere(string path)
            {
                int letter = path.Length > 2 && path[1] == ':' ? (path[0] | 32) - 'a' : -1;
                if ((uint)letter > 25) return true;
                if (drives[letter] == 0) drives[letter] = Directory.Exists(path.Substring(0, 2) + "\\") ? 1 : 2;
                return drives[letter] == 1;
            }
            if (refused != null) foreach (var link in needed) if (refused.Contains((files[link.Run], link.Line))) link.Why = Refused;
            var since = new PutBackSince(file, () => needed.Where(link => !link.Left).SelectMany(link => new[] { (link.To, link.Whole), (link.Here.Path(), link.Whole) }));
            if (look || links.Count > own.Count) Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, needed.Count, Math.Max(16, needed.Count / (Environment.ProcessorCount * 8) + 1)), new ParallelOptions { CancellationToken = ct }, range =>
            {
                for (int i = range.Item1; i < range.Item2; i++) if (!needed[i].Left) needed[i].Why ??= Obstacle(needed[i], IsThere, since, ct);
            });
            needed.Sort((a, b) => a.After(b) ? -1 : a == b ? 0 : 1);
            foreach (var link in needed)
                if (link.Why == null && link.First != null)
                    foreach (var first in link.First)
                        if (first.Why != null)
                        {
                            var root = link.Root = first.Root ?? first;
                            link.Why = first == link.On ? first.Why : link.To + (root.Why == Refused ? ": a later change must be undone first, but that change cannot be undone"
                                : ": a later change must be undone first, but that change cannot be undone. " + root.Why);
                            break;
                        }

            foreach (var link in needed) link.Needed = false;
            needed.Clear();
            foreach (var link in mine)
                if (link.Why == null) { way.Can++; Need(link); }
                else if (link.Why != Refused) way.Problems.Add(link.Why);
            needed.Sort((a, b) => a.After(b) ? -1 : a == b ? 0 : 1);
            way.Stays();
            WayBack.Part part = null;
            int current = -1;
            foreach (var link in needed)
            {
                if (link.Run != current) way.Parts.Add(part = new WayBack.Part(way, current = link.Run, files[link.Run]));
                if (link.Left)
                {
                    part.Folders.Add(link.Line);
                    continue;
                }
                part.Lines.Add(link.Line);
                string to = link.Here.Path(), from = link.Origin.Path();
                if (!string.Equals(to, link.To, StringComparison.OrdinalIgnoreCase) || !string.Equals(from, link.From, StringComparison.OrdinalIgnoreCase))
                    part.Elsewhere[link.Line] = (from, to);
                places.Back(link);
            }
            // (what cannot be read of the run itself is still reported)
            if (!way.Parts.Any(one => one.Own)) way.Parts.Add(new WayBack.Part(way, 0, file));
            return way;
        }

        const string Refused = "";   // reported already

        /// <summary>
        /// Takes a run back the way that was found: what later runs did to its items first, the latest of them first. An item that
        /// does not go back after all keeps those back that wait for it, and nothing else.
        /// </summary>
        /// <param name="problems">What did not go back, and why.</param>
        /// <returns>How many items of the run itself are back.</returns>
        internal static int Undo(WayBack way, Progress progress, CancellationToken ct, out List<string> problems)
        {
            problems = new List<string>();
            string file = way.File;
            var refused = new HashSet<(string, int)>();
            // By the place each item had before any of it, where it is after all of it.
            var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var first = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int back = 0;
            while (way.Parts.Count > 0 && !ct.IsCancellationRequested)
            {
                var part = way.Parts[0];
                progress.PutBack = new Dictionary<string, string>();
                try
                {
                    back = Undo(part.File, progress, ct, out var found, part);
                    problems.AddRange(found);
                }
                finally
                {
                    foreach (var item in progress.PutBack)
                    {
                        string was = first.TryGetValue(item.Key, out string start) ? start : item.Key;
                        first.Remove(item.Key);
                        all[was] = item.Value;
                        if (item.Value != null) first[item.Value] = was;
                    }
                    progress.PutBack = all;
                }
                way.Follow(part);
                if (part.Own) break;
                back = 0;
                way.Parts.RemoveAt(0);
                if (ct.IsCancellationRequested || part.Lines.All(part.Back.Contains)) continue;
                foreach (int line in part.Lines) if (!part.Back.Contains(line)) refused.Add((part.File, line));
                way = FindWayBack(file, ct, look: false, refused: refused);
            }
            if (!ct.IsCancellationRequested) problems.AddRange(way.Problems);
            return back;
        }

        /// <summary>Why an item cannot go back now, or null. What a later step moved on is judged by that step.</summary>
        static string Obstacle(Link link, Func<string, bool> IsThere, PutBackSince since, CancellationToken ct)
        {
            string to = link.Here.Path(), from = link.Origin.Path();
            if (!IsThere(to)) return to + ": its drive is not connected";
            if (!IsThere(from)) return from + ": its drive is not connected";
            bool same = string.Equals(from, to, StringComparison.OrdinalIgnoreCase);
            if (link.On == null && link.GoneWith < 0)
            {
                var parts = link.Text.Split(JournalSeparator);
                long modified = 0, created = 0, id = 0;
                if (parts.Length < 4 || !ReadNumber(parts[3], out long size) || size < 0 || parts.Length > 4 && (!ReadNumber(parts[4], out modified) || modified < 0) ||
                    parts.Length > 5 && (!ReadNumber(parts[5], out created) || created < 0) || parts.Length > 6 && !ReadNumber(parts[6], out id))
                    return to + ": the Undo record does not clearly identify this file";
                if (id == 0 && (created == 0 || !link.Folder && modified == 0)) return to + ": Undo cannot tell for certain which item belongs here";
                uint flags = Native.FILE_FLAG_OPEN_REPARSE_POINT | Native.FILE_FLAG_BACKUP_SEMANTICS;
                using var item = Native.CreateFileW(Organizer.Long(to), Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, flags, IntPtr.Zero);
                if (item.IsInvalid)
                {
                    int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                    if (error != 2 && error != 3) return null;   // (in use or locked: that can be over by then, and is checked again)
                    using var back = Native.CreateFileW(Organizer.Long(from), Native.FILE_READ_ATTRIBUTES, Native.FILE_SHARE_ALL, IntPtr.Zero, Native.OPEN_EXISTING, flags, IntPtr.Zero);
                    return !back.IsInvalid && Organizer.GetFileInformationByHandle(back, out var there) && id != 0 &&
                        (((long)there.IndexHigh << 32) | there.IndexLow) == id && there.CreationTime == created ? null : to + ": " + NoLonger(link.Folder);
                }
                if (!Organizer.GetFileInformationByHandle(item, out var info)) return null;
                if (link.Text[0] == 't')
                {
                    parts[1] = from;
                    parts[2] = to;
                    if (!Transferred.Read(parts, out var moved)) return to + ": the Undo record does not clearly identify this file";
                    // (with later steps in it that go back first, all of it is compared once they are back)
                    bool later = link.Whole && link.First != null;
                    if (later ? info.CreationTime != created && !since.MadeAgain(to, ((long)info.IndexHigh << 32) | info.IndexLow) || link.Folder != ((info.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) : !moved.Is(item, info, since))
                        return to + (link.Folder && id == (((long)info.IndexHigh << 32) | info.IndexLow) && created == info.CreationTime
                            ? ": the contents of this folder changed after the move." : ": " + ChangedSince(link.Folder));
                    if (link.Whole && !later && !TreeUnchanged(to, moved.Changed, moved.Before, ct, since)) return to + ": the contents of this folder changed after the move.";
                }
                else
                {
                    long now = ((long)info.IndexHigh << 32) | info.IndexLow;
                    bool again = link.Folder && now != id && now != 0 && since.MadeAgain(to, now);   // (with a date and a number of its own)
                    if (link.Folder != ((info.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0) || !again && created > 0 && created != info.CreationTime ||
                        !link.Folder && (size != (((long)info.SizeHigh << 32) | info.SizeLow) || modified > 0 && modified != info.LastWriteTime) ||
                        id != 0 && id != now && !again && !(created > 0 && since.IsBack(to, link.Folder, size, modified, created, out long other) && (other == 0 || other == now)))
                        return to + ": " + ChangedSince(link.Folder);
                }
            }
            // Whether all that is there now goes before.
            static bool Goes(Place place, string path)
            {
                if (place?.Item?.Needed == true) return true;
                if (place?.Made?.Needed != true) return false;
                try { return Directory.EnumerateFileSystemEntries(Organizer.Long(path)).All(entry => Goes(place.Child(Path.GetFileName(entry), false), path + "\\" + Path.GetFileName(entry))); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return false; }
            }
            if (!same && !link.Kept && link.Origin.Item?.Needed != true && GetFileAttributesW(Organizer.Long(from)) != uint.MaxValue && !Goes(link.Origin, from) &&
                link.First?.Any(first => first.Folder && Safety.Holds(first.Here.Path(), from)) != true)   // (it goes with a folder that has this name only now)
                return from + ": its old name is now taken";
            return null;
        }
    }
}
