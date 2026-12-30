using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core;
using Spacetide.Core.Duplicates;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>
    /// What is directly in a folder, read from the disk in one go: for the window that picks files and for the panels of Commander.
    /// It holds a name, a size, a date and the attributes of each item side by side; a row, its path and its icon are made only for
    /// what is on screen.  Another order or a filter needs no second look at the disk.
    /// </summary>
    internal sealed class FolderContents
    {
        /// <summary>The folder; null for the drives of this PC.  With <see cref="Found"/> the one that was searched, null for the whole PC.</summary>
        internal readonly string Folder;
        /// <summary>It is what a search found: each item is in a folder of its own.</summary>
        internal readonly bool Found;
        /// <summary>What was searched for, to be marked in the names.</summary>
        internal readonly NameSearch.Query Query;
        readonly string _searched;
        /// <summary>The folder an item was found in; empty for what is in the folder itself.</summary>
        internal string Where(int at) => Found ? PlaceFinder.Where(_paths[at], _searched) ?? "" : "";
        /// <summary>It is the drives of this PC, and what stands under them.</summary>
        internal bool Places => Folder == null && !Found;
        readonly string[] _names, _paths;   // (the paths only of drives, pinned folders and what was found)
        readonly long[] _sizes, _modified;   // (a folder's size: -1; of a drive, what is free)
        readonly uint[] _attributes;
        long[] _folders;                    // what the folders in it hold, where a scan knows

        internal int Count => _names.Length;
        /// <summary>The size of the largest file; -1 without files.</summary>
        internal readonly long Largest = -1;

        internal FolderContents(string folder, CancellationToken token)
        {
            Folder = folder;
            var rules = IgnoredPaths.Current;
            var held = new List<long>();
            if (FarFolder.FileOf(folder) is { } zip) Zip = FarFolder.Open(zip, token);
            var files = rules.Hides(folder) ? new List<FolderListing.Item>() : Zip != null ? Zip.Contents(folder, held) : FolderListing.Contents(folder, token);
            if (files == null) throw new IOException(Words.Get("Couldn’t open this folder. Choose a different location."));
            if (rules.Active && Zip == null) files.RemoveAll(item => rules.Hides(FileTree.Join(folder, item.Name)));
            int count = files.Count;
            (_names, _sizes, _modified, _attributes) = (new string[count], new long[count], new long[count], new uint[count]);
            for (int i = 0; i < count; i++)
            {
                var file = files[i];
                (_names[i], _sizes[i], _modified[i], _attributes[i]) = (file.Name, (file.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) != 0 ? -1 : file.Size, file.Modified, file.Attributes);
                if (_sizes[i] > Largest) Largest = _sizes[i];
            }
            if (Zip == null) return;
            _folders = held.ToArray();
            Scanned = true;     // (what a server's folders hold is not counted)
        }

        /// <summary>The ZIP file or the server it is in; null for a folder of a drive.</summary>
        internal readonly FarFolder Zip;

        /// <summary>What a search found, in the order it came.</summary>
        /// <param name="folder">The folder that was open for it.</param>
        /// <param name="searched">The place that was searched; null for the whole PC.</param>
        internal FolderContents(string folder, IReadOnlyList<PlaceFinder.Found> found, NameSearch.Query query, string searched)
        {
            (Folder, Found, Query, _searched, Scanned) = (folder, true, query, searched, true);   // (nothing is counted for it)
            int count = found.Count;
            (_names, _paths, _sizes, _modified, _attributes) = (new string[count], new string[count], new long[count], new long[count], new uint[count]);
            for (int i = 0; i < count; i++)
            {
                var one = found[i];
                (_names[i], _paths[i], _sizes[i], _modified[i], _attributes[i]) = (one.Name, one.Path, one.Folder ? -1 : one.Bytes, one.Modified, one.Attributes);
                if (_sizes[i] > Largest) Largest = _sizes[i];
                if (!one.Folder || one.Bytes < 0) continue;
                _folders ??= Enumerable.Repeat(-1L, count).ToArray();
                _folders[i] = one.Bytes;
            }
        }

        /// <summary>An in-memory sample for Settings and the page checks.</summary>
        internal FolderContents(string folder, string[] names, long[] sizes, uint[] attributes = null, long[] modified = null)
        {
            (Folder, _names, _sizes, _modified, _attributes) = (folder, names, sizes, modified ?? new long[names.Length], attributes ?? new uint[names.Length]);
        }

        internal static FolderContents SampleDrives(params VolumeInfo[] drives) =>
            new FolderContents(drives.ToList(), drives, Array.Empty<string>(), new List<(int, string)>());

        /// <summary>The drives of this PC as they were read; null for the contents of a folder.</summary>
        internal readonly List<VolumeInfo> Volumes;
        readonly VolumeInfo[] _drives;

        // The folders Windows made for a person: the name, the sign on the folder and its color.
        static readonly (Environment.SpecialFolder Of, string Name, string Sign, string Ink)[] OwnFolders =
        {
            (Environment.SpecialFolder.DesktopDirectory, "Desktop", "ItemLocations", "Accent"), (Environment.SpecialFolder.UserProfile, "Downloads", "ItemDownload", "Success"),
            (Environment.SpecialFolder.MyDocuments, "Documents", "ItemDocuments", "ItemInkDocuments"), (Environment.SpecialFolder.MyPictures, "Pictures", "ItemImages", "ItemInkImages"),
            (Environment.SpecialFolder.MyMusic, "Music", "ItemAudio", "ItemInkAudio"), (Environment.SpecialFolder.MyVideos, "Videos", "ItemVideo", "ItemInkVideo"),
        };
        readonly int[] _own;     // which of them stand under the drives and the pinned folders

        /// <summary>The sign and the color of a folder Windows made for a person; null for any other item.</summary>
        internal (string Sign, string Ink)? Sign(int at) => _own != null && at >= Count - _own.Length ? (OwnFolders[_own[at - Count + _own.Length]].Sign, OwnFolders[_own[at - Count + _own.Length]].Ink) : null;

        static string PathOf(int own)
        {
            string folder = Environment.GetFolderPath(OwnFolders[own].Of);
            if (OwnFolders[own].Name != "Downloads") return folder;
            // (.NET Framework has no name for this one)
            return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}", null) as string ??
                System.IO.Path.Combine(folder, "Downloads");
        }

        FolderContents(List<VolumeInfo> volumes, VolumeInfo[] drives, string[] pinned, List<(int Own, string Path)> own)
        {
            (Volumes, _drives, _own) = (volumes, drives, own.ConvertAll(one => one.Own).ToArray());
            pinned = pinned.Concat(own.Select(one => one.Path)).ToArray();
            int count = drives.Length + pinned.Length;
            (_names, _paths, _sizes, _modified, _attributes) = (new string[count], new string[count], new long[count], new long[count], new uint[count]);
            for (int i = 0; i < count; i++)
            {
                var drive = Drive(i);
                _paths[i] = drive?.Root ?? pinned[i - drives.Length];
                (_names[i], _sizes[i], _attributes[i]) = (drive?.DisplayNameIn(Words.Get) ?? (i >= count - _own.Length ? Words.Get(OwnFolders[_own[i - count + _own.Length]].Name) : Pins.NameOf(_paths[i])),
                    drive is { Waits: false } ? drive.FreeBytes : -1, Native.FILE_ATTRIBUTE_DIRECTORY);
            }
        }

        internal VolumeInfo Drive(int at) => at < _drives?.Length ? _drives[at] : null;
        /// <summary>How much of a drive is used, from 0 to 1; 0 for all else.</summary>
        internal double Used(int at) => Drive(at) is { TotalBytes: > 0 } drive ? (double)drive.UsedBytes / drive.TotalBytes : 0;
        /// <summary>How large it is beside the largest item listed (<see cref="Compare"/>); 0 while its size is not known.</summary>
        internal double Share(int at) => _most > 0 && Size(at) is > 0 and var size ? Math.Min(1, size / (double)_most) : 0;
        long _most;

        /// <summary>The items the sizes are to be compared among; null for none of them.</summary>
        internal void Compare(int[] listed)
        {
            _most = 0;
            if (listed != null && !Places)
                foreach (int at in listed) _most = Math.Max(_most, Size(at));
        }

        /// <summary>The drives of this PC, and under them the pinned folders of those that are connected.</summary>
        /// <param name="own">Then a person's own folders as well: Desktop, Downloads and so on.</param>
        internal static FolderContents Drives(string[] pinned, bool own = false)
        {
            var drives = DriveWatch.List();
            Func<int, string> folder = PathOf;
            Predicate<string> there = Directory.Exists;
#if TESTS
            if (HomeView.FakeDrives != null) (folder, there) = (at => @"C:\Users\Alex\" + OwnFolders[at].Name, _ => true);
#endif
            var rules = IgnoredPaths.Current;
            pinned = pinned.Where(path => !ScanSet.IsDriveRoot(path) && !Wsl.ReadOnly(path) && Pins.Connected(path) && !rules.Hides(path)).ToArray();
            var folders = new List<(int, string)>();
            for (int i = 0; own && i < OwnFolders.Length; i++)
                if (folder(i) is { Length: > 3 } path && !pinned.Contains(path, StringComparer.OrdinalIgnoreCase) && !rules.Hides(path) && there(path)) folders.Add((i, path));
            return new FolderContents(drives, drives.Where(drive => !rules.Hides(drive.Root)).OrderBy(drive => drive.Root, StringComparer.OrdinalIgnoreCase).ToArray(), pinned, folders);
        }

        /// <summary>The drives of this PC, for a search of all of it. They are not asked for every letter that is typed: only when
        /// one came or went, as long as one of them is not ready, and after a while (a card taken out leaves its letter there).</summary>
        internal static string[] Roots()
        {
            string letters = string.Concat(VolumeInfo.LocalLetters());
            var known = _local;
            if (known?.Item1 != letters || Environment.TickCount - known.Item3 > DrivesKept)
            {
                known = Tuple.Create(letters, DriveWatch.List().ConvertAll(drive => drive.Root), Environment.TickCount);
                _local = known.Item2.Count == letters.Length ? known : null;
            }
            var roots = known.Item2;
#if TESTS
            if (HomeView.FakeDrives != null) roots = DriveWatch.List().ConvertAll(drive => drive.Root);
#endif
            var rules = IgnoredPaths.Current;
            return roots.Where(root => !rules.Hides(root)).OrderBy(root => root, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        static Tuple<string, List<string>, int> _local;     // the letters, the drives that answered to them, and when
        internal static int DrivesKept = 10_000;            // ms

        /// <summary>What the scans at hand know of the folders that stand among the drives.</summary>
        internal void TakePlaces(Func<string, (FileTree Tree, int Node)> held)
        {
            for (int i = _drives.Length; i < Count; i++)
                if (held(_paths[i]) is (var tree, var node) && tree != null)
                {
                    _folders ??= Enumerable.Repeat(-1L, Count).ToArray();
                    _folders[i] = tree.Size[node];
                }
        }

        internal string Name(int at) => _names[at];
        // Several pinned folders can have the same display name. Within a folder the name alone identifies a row.
        internal string Key(int at) => (_paths ?? _names)[at];
        internal string Path(int at) => _paths?[at] ?? FileTree.Join(Folder, _names[at]);
        internal bool IsFolder(int at) => (_attributes[at] & Native.FILE_ATTRIBUTE_DIRECTORY) != 0;
        internal bool IsLink(int at) => new FolderEntry { Attributes = _attributes[at] }.IsLink;
        /// <summary>A copy that is not finished counts as hidden: it has a name of its own until it is.</summary>
        internal bool IsHidden(int at) => (_attributes[at] & Native.FILE_ATTRIBUTE_HIDDEN) != 0 ||
            _names[at].StartsWith(".~", StringComparison.Ordinal) && _names[at].EndsWith(Core.Copy.CopyRun.PartEnding, StringComparison.Ordinal);
        /// <summary>Reading it would download it.</summary>
        internal bool IsCloudOnly(int at) => new FolderEntry { Attributes = _attributes[at] }.IsCloudOnly;
        internal uint Attributes(int at) => _attributes[at];
        internal long Modified(int at) => _modified[at];
        /// <summary>What the name of a file ends in, such as "mp4"; empty for a folder and for a name without an ending that says anything.</summary>
        internal string Ending(int at) => IsFolder(at) ? "" : FileEnding(_names[at]);
        internal static string FileEnding(string name) => EndingFrom(name) is var from && from > 0 ? name.Substring(from) : "";
        internal string Type(int at) => Places ? "" : FileType(_names[at], IsFolder(at));
        internal static string FileType(string name, bool folder = false) => folder ? Words.Get("Folder") :
            FileEnding(name) is var ending && ending.Length > 0 ? string.Format(Words.Get("{0} file"), ending.ToUpperInvariant()) : Words.Get("File");
        // (as FileTypes reads it)
        static int EndingFrom(string name) => name.Length == 0 || name.LastIndexOf('.', name.Length - 1, Math.Min(name.Length, 10)) is var dot && (dot <= 0 || dot == name.Length - 1) ? 0 : dot + 1;
        /// <summary>A file's size, what a scan says a folder holds, or -1 where that is not known.  Of a drive, what is free.</summary>
        internal long Size(int at) => _folders != null && _folders[at] >= 0 ? _folders[at] : _sizes[at];

        /// <summary>Where the item of this name is, a drive also by its path; -1 for none.  Some folders tell capitals apart: the very name goes first.</summary>
        internal int Find(string name, bool exact = false)
        {
            int near = -1;
            for (int i = 0; i < Count; i++)
                if (_names[i] == name || _paths?[i] == name) return i;
                else if (near < 0 && !exact && (string.Equals(_names[i], name, StringComparison.OrdinalIgnoreCase) || _paths != null && string.Equals(_paths[i], name, StringComparison.OrdinalIgnoreCase))) near = i;
            return near;
        }

        /// <summary>Where each item is, by its <see cref="Key"/>: for many that are to be found.</summary>
        internal Dictionary<string, int> ByKey()
        {
            var places = new Dictionary<string, int>(Count, StringComparer.Ordinal);
            for (int i = 0; i < Count; i++) places[Key(i)] = i;
            return places;
        }

        /// <summary>Whether each item is missing in another folder, or is there with another size or last change.  Of a folder: with another size, where both are known.</summary>
        internal bool[] Differs(FolderContents other)
        {
            var theirs = new Dictionary<string, int>(other.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < other.Count; i++) theirs[other._names[i]] = i;
            var differs = new bool[Count];
            for (int i = 0; i < Count; i++)
                differs[i] = !theirs.TryGetValue(_names[i], out int at) || IsFolder(i) != other.IsFolder(at) ||
                    (IsFolder(i) ? Size(i) >= 0 && other.Size(at) >= 0 && Size(i) != other.Size(at) : _sizes[i] != other._sizes[at] || SimilarFolders.Moment(_modified[i]) != SimilarFolders.Moment(other._modified[at]));
            return differs;
        }

        /// <summary>The folders in it, by their names.</summary>
        /// <param name="files">And after them the files.</param>
        internal int[] Folders(bool hidden, CancellationToken token, bool files = false)
        {
            var found = Enumerable.Range(0, Count).Where(at => (files || IsFolder(at)) && (hidden || !IsHidden(at))).ToArray();
            var order = _paths != null ? null : InOrder(Array.ConvertAll(found, Name), Array.ConvertAll(found, IsFolder), null, false, token);
            return order == null ? found : Array.ConvertAll(order, at => found[at]);
        }

        /// <summary>These items as a tree of their own, for a map of them: a folder is one box.  Null while the size of one is not known.</summary>
        internal FileTree Drawn(IReadOnlyList<int> places, CancellationToken token)
        {
            foreach (int at in places) if (Size(at) < 0) return null;
            using var made = new TreeBuilder(places.Count * 2 + 1, places.Count * 24 + 64, false);
            int root = made.AddNode(-1, Folder ?? "…", NodeFlags.Directory);
            for (int i = 0; i < places.Count; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                int at = places[i], node = made.AddNode(root, Name(at), IsFolder(at) ? NodeFlags.Directory : NodeFlags.None);
                if (IsFolder(at)) node = made.AddNode(node, "…", NodeFlags.None);
                made.Size[node] = made.Alloc[node] = Size(at);
                made.Modified[node] = Modified(at);
            }
            return FileTree.Build(made, root, Folder ?? "…", SizeMetric.Logical);
        }

        /// <summary>The folder read again says the same: a list of it can stay as it is.</summary>
        internal bool Same(FolderContents other)
        {
            if (Count != other.Count || (_folders == null) != (other._folders == null)) return false;
            if (_paths != null && (other._paths == null || !_paths.SequenceEqual(other._paths))) return false;
            for (int i = 0; i < Count; i++)
                if (_modified[i] != other._modified[i] || _sizes[i] != other._sizes[i] || _attributes[i] != other._attributes[i] || _names[i] != other._names[i] ||
                    _folders != null && _folders[i] != other._folders[i]) return false;
            return true;
        }

        /// <summary>A scan told what its folders hold.</summary>
        internal bool Scanned { get; private set; }
        internal bool HasFolders => Array.Exists(_attributes, one => (one & Native.FILE_ATTRIBUTE_DIRECTORY) != 0);

        /// <summary>Takes the sizes of the folders in it from the scan that has them.  Nothing is scanned for it.</summary>
        internal void TakeSizes((FileTree Tree, int Node) scan)
        {
            var (tree, node) = scan;
            if (tree == null) return;
            Scanned = true;
            var known = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (int child in tree.Children(node))
                if (tree.IsDir(child) && tree.IsAlive(child) && !tree.Has(child, NodeFlags.Virtual | NodeFlags.Metadata)) known[tree.GetName(child)] = tree.Size[child];
            if (known.Count == 0) return;
            var sizes = new long[Count];
            for (int i = 0; i < Count; i++) sizes[i] = IsFolder(i) && known.TryGetValue(_names[i], out long size) ? size : -1;
            _folders = sizes;
        }

        // The folders whose size was counted here, not taken from a scan: 1, 2 where that is to be done once more, 3 while it is done.
        byte[] _counted;

        internal void Counted(int at, long size)
        {
            ToBeCounted();
            _folders[at] = size;
            if (_counted[at] != 2) _counted[at] = 1;     // (something changed in it meanwhile: once more)
        }

        /// <summary>These are counted from now on: what changes in them until that is told has them counted once more.</summary>
        internal void Counting(int[] places)
        {
            ToBeCounted();
            foreach (int at in places) _counted[at] = 3;
        }

        void ToBeCounted()
        {
            if (_folders == null)
            {
                var sizes = new long[Count];
                for (int i = 0; i < Count; i++) sizes[i] = -1;
                _folders = sizes;
            }
            _counted ??= new byte[Count];
        }

        /// <summary>Keeps what was counted when the folder was read before.</summary>
        internal void TakeCounted(FolderContents before)
        {
            if (before._counted == null) return;
            var places = before.ByKey();
            for (int i = 0; i < Count; i++)
            {
                if (!IsFolder(i) || Size(i) >= 0 || !places.TryGetValue(_names[i], out int was) || before._counted[was] == 0) continue;
                Counted(i, before._folders[was]);
                _counted[i] = before._modified[was] != _modified[i] ? (byte)2 : before._counted[was];
            }
        }

        /// <summary>What was counted is to be counted once more: all of it, or the folders in which something changed.</summary>
        internal void CountAgain(IEnumerable<string> changed)
        {
            if (_counted == null) return;
            HashSet<string> names = null;
            if (changed != null)
            {
                string start = FileTree.Join(Folder, "");
                names = new HashSet<string>(changed.Where(path => path.Length > start.Length && path.StartsWith(start, StringComparison.OrdinalIgnoreCase))
                    .Select(path => path.Substring(start.Length).Split('\\')[0]), StringComparer.OrdinalIgnoreCase);
                if (names.Count == 0) return;
            }
            for (int i = 0; i < Count; i++)
                if (_counted[i] is 1 or 3 && names?.Contains(_names[i]) != false) _counted[i] = 2;
        }

        /// <summary>The folders in it that no scan knows and that were not counted.  A link is no folder of its own, and one that is only in the cloud would be downloaded.</summary>
        internal int[] ToCount() => Folder == null || Found || Zip != null ? Array.Empty<int>() :
            Enumerable.Range(0, Count).Where(at => IsFolder(at) && !IsLink(at) && !IsCloudOnly(at) && (_counted?[at] is byte state && state > 0 ? state > 1 : Size(at) < 0)).ToArray();

        /// <summary>The places of its items in the order asked for; null when they are in it already.  Folders without a known size come
        /// first whichever way round.</summary>
        /// <param name="key">Null for what was found: as it came, the best match first.</param>
        /// <param name="byName">The previous listing when it was sorted by name ascending.</param>
        /// <param name="order">That listing's full, unfiltered permutation, null for the order on disk.</param>
        internal int[] Order(string key, bool descending, CancellationToken token, FolderContents byName = null, int[] order = null)
        {
            token.ThrowIfCancellationRequested();
            if (Found ? key == null : _paths != null && key == "name" && !descending) return null;   // (the drives by their letters, then the pinned folders as they are pinned)
            if (byName != null && _paths == null && key == "name" && !descending &&
                RefreshOrder(byName, order, token, out var refreshed)) return refreshed;
            long[] values = null;
            if (key == "changed") values = _modified;
            else if (key == "type")
            {
                var types = Types(token, out var endings);
                if (byName == this && _paths == null && Count >= 1024 && StrictNames(order, token))
                    return GroupByType(types, endings, order, descending, token);
                var rank = new long[endings.Length];
                for (int i = 0; i < endings.Length; i++) rank[endings[i]] = i;
                values = Array.ConvertAll(types, at => at >= 0 ? rank[at] : descending ? long.MaxValue : -1);
            }
            else if (key == "where")
            {
                var places = Array.ConvertAll(_paths, FileTree.FolderOf);
                var all = places.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                Array.Sort(all, Organizer.LogicalComparer.Instance);
                var rank = new Dictionary<string, long>(all.Length, StringComparer.OrdinalIgnoreCase);
                foreach (string place in all) rank[place] = rank.Count;
                values = Array.ConvertAll(places, place => rank[place]);
            }
            else if (key == "size")
            {
                values = new long[Count];
                for (int i = 0; i < Count; i++) values[i] = Size(i) is var size && size >= 0 ? size : descending ? long.MaxValue : -1;
            }
            var folders = new bool[Count];
            for (int i = 0; i < Count; i++) folders[i] = IsFolder(i);
            var sorted = InOrder(Found ? _names : _paths ?? _names, folders, values, descending, token);
            return Places ? (sorted ?? Enumerable.Range(0, Count)).OrderBy(at => Drive(at) == null).ToArray() : sorted;   // (the drives first, then the folders)
        }

        // Read every entry as usual. A change of size or date cannot move a row in name order.
        // For a single insertion or deletion adjust the old indices, then check the entire order.
        bool RefreshOrder(FolderContents before, int[] order, CancellationToken token, out int[] result)
        {
            result = null;
            int delta = Count - before.Count;
            if (delta < -1 || delta > 1) return false;
            int common = Math.Min(Count, before.Count), at = 0;
            while (at < common && _names[at] == before._names[at] && IsFolder(at) == before.IsFolder(at))
            {
                if ((at & 4095) == 0) { WorkPause.Point(token); token.ThrowIfCancellationRequested(); }
                at++;
            }
            if (delta == 0)
            {
                result = order;
                return at == Count;
            }
            if (Count < 1024 || order == null) return false;
            var items = new int[Count];
            int written = 0;
            for (int i = 0; i < order.Length; i++)
            {
                if ((i & 4095) == 0) { WorkPause.Point(token); token.ThrowIfCancellationRequested(); }
                int old = order[i];
                if (delta < 0 && old == at) continue;
                items[written++] = old < at ? old : old + delta;
            }
            if (delta > 0)
            {
                int lo = 0, hi = written;
                while (lo < hi)
                {
                    int mid = lo + (hi - lo) / 2;
                    if (CompareNames(items[mid], at) < 0) lo = mid + 1;
                    else hi = mid;
                }
                Array.Copy(items, lo, items, lo + 1, written - lo);
                items[lo] = at;
            }
            result = items;
            return StrictNames(items, token);
        }

        // A tie under Windows' natural comparison can change places in a full sort. Keep the ordinary sort for those.
        bool StrictNames(int[] order, CancellationToken token) => order == null ||
            ParallelSort.Ordered(0, Count, i => CompareNames(order[i - 1], order[i]) < 0, token);

        int CompareNames(int a, int b) => IsFolder(a) != IsFolder(b) ? (IsFolder(a) ? -1 : 1) :
            Organizer.LogicalComparer.Instance.Compare(_names[a], _names[b]);

        // Names within a type are always ascending. Give each ending a run and fill it in the previous name order.
        int[] GroupByType(int[] types, int[] endings, int[] order, bool descending, CancellationToken token)
        {
            if (endings.Length <= 1) return order;
            var next = new int[endings.Length + 1];   // folders use slot zero
            foreach (int type in types) next[type + 1]++;
            int start = next[0];
            next[0] = 0;
            for (int i = 0; i < endings.Length; i++)
            {
                int slot = endings[descending ? endings.Length - 1 - i : i] + 1;
                int count = next[slot];
                next[slot] = start;
                start += count;
            }
            var result = new int[Count];
            for (int i = 0; i < Count; i++)
            {
                if ((i & 4095) == 0) { WorkPause.Point(token); token.ThrowIfCancellationRequested(); }
                int at = order?[i] ?? i;
                result[next[types[at] + 1]++] = at;
            }
            return result;
        }

        /// <summary>The ending number of each file (-1 for folders), and the endings in alphabetical order.</summary>
        int[] Types(CancellationToken token, out int[] order)
        {
            var places = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var endings = new List<string>();
            var of = new int[Count];
            for (int i = 0; i < Count; i++)
            {
                if ((i & 4095) == 0) { WorkPause.Point(token); token.ThrowIfCancellationRequested(); }
                if (IsFolder(i)) { of[i] = -1; continue; }
                // (files of one kind stand together: most have the ending of the one before)
                int from = EndingFrom(_names[i]), length = from == 0 ? 0 : _names[i].Length - from, before = i == 0 ? -1 : of[i - 1];
                if (before >= 0 && endings[before].Length == length && string.Compare(_names[i], from, endings[before], 0, length, StringComparison.OrdinalIgnoreCase) == 0) { of[i] = before; continue; }
                string ending = length == 0 ? "" : _names[i].Substring(from);
                if (!places.TryGetValue(ending, out of[i]))
                {
                    places[ending] = of[i] = endings.Count;
                    endings.Add(ending);
                }
            }
            order = Enumerable.Range(0, endings.Count).OrderBy(at => endings[at], StringComparer.OrdinalIgnoreCase).ToArray();
            return of;
        }

        /// <summary>The places of items in the order asked for.  By name (without <paramref name="values"/>), folders come first and IMG2
        /// before IMG10, as in File Explorer; items alike in what is asked for follow each other by name. Null when already in order.</summary>
        internal static int[] InOrder(string[] names, bool[] folders, long[] values, bool descending, CancellationToken token)
        {
            var logical = Organizer.LogicalComparer.Instance;
            int way = descending ? -1 : 1, named = values == null ? way : 1;
            int Compare(int a, int b) => values != null && values[a] != values[b] ? way * values[a].CompareTo(values[b])
                : folders[a] != folders[b] ? (folders[a] ? -named : named) : named * logical.Compare(names[a], names[b]);
            return ParallelSort.Order(names.Length, Compare, token, least: 1024);
        }

        // In panel navigation a mounted partition has its own shortcut. Stop there
        // instead of reading the distro root, /mnt and unrelated mounts on the way.
        internal static List<string> PanelPath(string folder, WslMount[] linux)
        {
            var way = new List<string>();
            bool bridge = linux.Length != 0 && Wsl.ReadOnly(folder);
            for (string at = folder; at != null; at = ParentOf(at))
            {
                if (bridge && Wsl.TryParse(at, out string distro, out string inside) &&
                    Array.Find(linux, m => string.Equals(m.Distro, distro, StringComparison.OrdinalIgnoreCase) &&
                        (m.Partition ? m.Folder == inside : inside == "/")) is { } root)
                {
                    way.Add(root.Path);
                    break;
                }
                way.Add(at);
            }
            way.Reverse();
            return way;
        }

        // (By the text: Path.GetDirectoryName refuses names Linux wrote. Above a drive or a share there is nothing to open.)
        internal static string ParentOf(string path)
        {
            string up = FileTree.Above(path.Length > 3 ? path.TrimEnd('\\') : path);
            return up != null && up.StartsWith(@"\\", StringComparison.Ordinal) && up.IndexOf('\\', 2) < 0 ? null : up;
        }

        /// <summary>This folder, or while it is not there the next one above it, up to <paramref name="top"/>.</summary>
        internal static string Nearest(string at, string top, Func<string, bool> there)
        {
            while (at != null && !(top != null && PlaceFinder.SamePath(at, top)) && !there(at)) at = ParentOf(at);
            return at ?? top;
        }
    }
}
