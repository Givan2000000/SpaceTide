using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Spacetide.Core
{
    public sealed unsafe partial class FileTree
    {
        // Reuse only rows appended by edits. A folder always reuses a folder slot,
        // so surviving node numbers and the directory rank bitmap stay valid.
        struct EditSpace
        {
            internal int First;
            internal (int Next, int Count) Files, Folders;
            internal int ChildBase, NameBase, WideBase, Names, Wide, UnusedNames, UnusedWide;

            internal EditSpace(FileTree tree)
            {
                First = tree.Count;
                Files = Folders = default;
                ChildBase = tree.ChildExtent;
                NameBase = Names = tree.Names.Length;
                WideBase = Wide = tree.WideNames.Length;
                UnusedNames = UnusedWide = 0;
            }
        }

        EditSpace _space;
        List<int> _detached;

        // Delete takes branches off the visible tree immediately. Reclaim their
        // slots the next time the edited index is forked, never under its readers.
        void Detach(int id)
        {
            Flags[id] |= NodeFlags.Deleted;
            _hasDeleted = true;
            // An original folder can also contain branches added since the scan, and a file with
            // more names leaves its size to the next of them.
            if (_space.First > 0 && Count > _space.First && (id >= _space.First || IsDir(id) && ChildCount[id] > 0) ||
                HardLinkCount > 0 && (IsDir(id) ? ChildCount[id] > 0 : Has(id, NodeFlags.HardLink | NodeFlags.LinkDuplicate)))
                (_detached ??= new List<int>()).Add(id);
        }

        // Pack only slices added since the scan. An obsolete slice can be skipped
        // because a live one still points back to its owner at this exact offset.
        void PackChildren(CancellationToken stop)
        {
            int next = _space.ChildBase;
            for (int at = next; at < _childExtent;)
            {
                stop.ThrowIfCancellationRequested();
                int id = ChildList[at];
                int dir = (uint)id < Count ? Parent[id] : -1;
                if ((uint)dir >= Count || ChildStart[dir] != at || ChildCount[dir] == 0) { at++; continue; }
                int count = ChildCount[dir];
                if (at != next)
                {
                    ChildList.Writable(next, count);
                    Buffer.MemoryCopy(ChildList.Ptr + at, ChildList.Ptr + next, 4L * count, 4L * count);
                    ChildStart[dir] = next;
                }
                at += count;
                next += count;
            }
            _childExtent = next;
        }

        // The builder contains only newly discovered branches. Its synthetic parents
        // stand for directories already present in the scan, even on different drives.
        internal sealed class FolderEdits : IDisposable
        {
            readonly FileTree _old;
            internal readonly TreeBuilder Added;
            readonly Dictionary<int, int> _anchors = new Dictionary<int, int>();
            internal readonly Dictionary<int, long> Listed = new Dictionary<int, long>();
            internal readonly HashSet<int> Removed = new HashSet<int>();
            readonly List<(int Id, NodeFlags Flags, long Size, long Alloc, long Modified, long File)> _files =
                new List<(int, NodeFlags, long, long, long, long)>();

            internal FolderEdits(FileTree old)
            {
                _old = old;
                Added = new TreeBuilder(256, 4096, old.FileId != null);
                Added.AddNode(-1, "", NodeFlags.Directory);
            }

            public void Dispose() => Added.Dispose();

            internal int Anchor(int dir, string path, string root)
            {
                string relative = path.Substring(root.TrimEnd('\\').Length).Trim('\\');
                int id = Added.AddNode(0, relative, NodeFlags.Directory);
                _anchors.Add(id, dir);
                return id;
            }

            internal bool Replaced(int dir)
            {
                for (int p = dir; p >= 0; p = _old.Parent[p])
                {
                    if (Removed.Contains(p)) return true;
                    if (p == _old.Root) break;
                }
                return false;
            }

            internal void Compare(int id, FileTree listing, int child, NodeFlags flags)
            {
                long file = _old.FileId == null ? 0 : listing.FileId[child];
                if (_old.FileId != null && file != _old.FileId[id])
                    flags &= ~(NodeFlags.LinkDuplicate | NodeFlags.HardLink);
                bool secondary = (flags & NodeFlags.LinkDuplicate) != 0;
                long size = secondary ? 0 : listing.Size[child], alloc = secondary ? 0 : listing.Alloc[child];
                long modified = listing.Modified[child];
                if (flags != _old.Flags[id] || size != _old.Size[id] || alloc != _old.Alloc[id] ||
                    modified != _old.Modified[id] || file != (_old.FileId?[id] ?? 0))
                    _files.Add((id, flags, size, alloc, modified, file));
            }

            internal FileTree Apply(CancellationToken stop)
            {
                var old = _old;
                int n = old.Count, dirs = old.DirCount;
                var space = old._space.First == 0 ? new EditSpace(old) : old._space;
                const NodeFlags linked = NodeFlags.LinkDuplicate | NodeFlags.HardLink;
                List<int> released = new List<int>(), unlinked = null;
                int nextFile = 0, nextFolder = 0;
                void Release(int gone)
                {
                    foreach (int id in old.Descendants(gone, includeSelf: true))
                    {
                        stop.ThrowIfCancellationRequested();
                        released.Add(id);
                        if (id < space.First) continue;
                        if (old.NameStart[id] >= 0) space.UnusedNames += old.NameLen[id];
                        else space.UnusedWide += old.NameLen[id];
                    }
                }
                foreach (int gone in Removed) Release(gone);
                HashSet<int> deadParents = null;
                if (old._detached != null)
                {
                    // When a large original folder is gone, find the added branches
                    // by their links into it instead of walking all its original files.
                    long removed = 0;
                    foreach (int id in old._detached)
                        if (id < space.First) removed += (long)old.Files[id] + old.Dirs[id];
                    bool byParent = removed > old.Count - space.First;
                    foreach (int id in old._detached)
                        if (!byParent || id >= space.First) Release(id);
                    if (byParent && old.HardLinkCount > 0)
                        foreach (int gone in old._detached)
                        {
                            if (gone >= space.First) continue;
                            foreach (int id in old.Descendants(gone, includeSelf: true))
                            {
                                stop.ThrowIfCancellationRequested();
                                if (id < space.First && old.Has(id, linked)) (unlinked ??= new List<int>()).Add(id);
                            }
                        }
                    if (byParent)
                        for (int id = space.First; id < old.Count; id++)
                        {
                            stop.ThrowIfCancellationRequested();
                            int parent = old.Parent[id];
                            if ((uint)parent >= space.First || old.Has(id, NodeFlags.Deleted) || old.IsAlive(parent)) continue;
                            (deadParents ??= new HashSet<int>()).Add(parent);
                            Release(id);
                        }
                }

                int Take(bool folder)
                {
                    // Fill older holes first, then take a matching slot from this edit.
                    ref var pool = ref (folder ? ref space.Folders : ref space.Files);
                    while (pool.Count > 0 && pool.Next < old.Count)
                    {
                        int id = pool.Next++;
                        if ((id & 16383) == 0) stop.ThrowIfCancellationRequested();
                        if (old.Has(id, NodeFlags.Exists) || old.IsDir(id) != folder) continue;
                        pool.Count--;
                        return id;
                    }
                    ref int next = ref (folder ? ref nextFolder : ref nextFile);
                    while (next < released.Count)
                    {
                        int id = released[next++];
                        if (id >= space.First && old.IsDir(id) == folder) return id;
                    }
                    if (folder) dirs++;
                    return checked(n++);
                }

                // Repack the added names only when enough holes have accumulated.
                // No name or child slice in the original scan is moved.
                long waste = space.UnusedNames + 2L * space.UnusedWide;
                bool pack = waste > 0 && waste * 2 >= space.Names - space.NameBase + 2L * (space.Wide - space.WideBase);
                int names = space.Names, wide = space.Wide;
                if (pack) { names -= space.UnusedNames; wide -= space.UnusedWide; }
                var ids = new int[Added.Count];
                var children = new Dictionary<int, List<int>>();
                var changed = new HashSet<int>();
                List<int> Edit(int dir, bool added = false)
                {
                    if (children.TryGetValue(dir, out var result)) return result;
                    result = new List<int>();
                    if (!added)
                        foreach (int child in old.Children(dir))
                            if (!Removed.Contains(child)) result.Add(child);
                    children.Add(dir, result);
                    return result;
                }

                foreach (int gone in Removed) Edit(old.Parent[gone]);
                foreach (var pair in _anchors)
                {
                    ids[pair.Key] = pair.Value;
                    if (!Listed.ContainsKey(pair.Value))
                    {
                        if ((Added.Flags[pair.Key] & NodeFlags.Denied) != 0)
                            throw new Scanning.ScanException(string.Format(Scanning.ScanException.NotOpened, old.GetPath(pair.Value)));
                        Listed[pair.Value] = Added.Modified[pair.Key];
                    }
                }
                for (int i = 1; i < ids.Length; i++)
                {
                    if (Added.Parent[i] == 0) continue;
                    stop.ThrowIfCancellationRequested();
                    ids[i] = Take((Added.Flags[i] & NodeFlags.Directory) != 0);
                    if (Added.NameStart[i] >= 0) names = checked(names + Added.NameLen[i]);
                    else wide = checked(wide + Added.NameLen[i]);
                    int parent = Added.Parent[i];
                    Edit(ids[parent], Added.Parent[parent] != 0).Add(ids[i]);
                }

                // Reuse the original slice where it fits. A growing folder gets new space
                // at the end, leaving unrelated child lists at their original offsets.
                int length = old.ChildExtent;
                var starts = new Dictionary<int, int>();
                foreach (var pair in children)
                {
                    int dir = pair.Key, count = pair.Value.Count;
                    if (dir < old.Count && count <= old.ChildCount[dir]) starts.Add(dir, old.ChildStart[dir]);
                    else
                    {
                        if (dir < old.Count && old.ChildStart[dir] >= space.ChildBase &&
                            old.ChildStart[dir] + old.ChildCount[dir] == length)
                            length -= old.ChildCount[dir];
                        starts.Add(dir, length);
                        length = checked(length + count);
                    }
                }
                for (int i = Math.Min(nextFile, nextFolder); i < released.Count; i++)
                {
                    int id = released[i];
                    if (id < space.First) continue;
                    bool folder = old.IsDir(id);
                    if (i < (folder ? nextFolder : nextFile)) continue;
                    ref var pool = ref (folder ? ref space.Folders : ref space.Files);
                    if (pool.Count++ == 0 || id < pool.Next) pool.Next = id;
                }
                var t = old.Snapshot(n, dirs, length, names, wide);
                foreach (var pair in Listed)
                {
                    int dir = pair.Key;
                    if (t.Has(dir, NodeFlags.Denied)) { t.Flags[dir] &= ~NodeFlags.Denied; t.DeniedCount--; }
                    t.Modified[dir] = pair.Value;
                    changed.Add(dir);
                }
                var links = new HashSet<long>();
                void CheckLink(int id)
                {
                    if (t.FileId == null || t.IsDir(id) || t.FileId[id] is 0 or -1) return;
                    // For a handful of files a metadata query is cheaper than searching the
                    // entire ID column. Batch large imports and uncertain cases in one pass.
                    if (ids.Length + _files.Count > 64 || t.Has(id, linked) ||
                        !Native.QueryFile(t.GetPath(id), out _, out _, out _, out uint count) || count > 1)
                        links.Add(t.FileId[id]);
                }
                foreach (var file in _files)
                {
                    if (old.Has(file.Id, NodeFlags.HardLink) && (file.Flags & NodeFlags.HardLink) == 0)
                        t.HardLinkCount--;
                    t.Flags[file.Id] = file.Flags;
                    t.Size[file.Id] = file.Size;
                    t.Alloc[file.Id] = file.Alloc;
                    t.Modified[file.Id] = file.Modified;
                    if (t.FileId != null) t.FileId[file.Id] = file.File;
                    if (t.FileId != null && old.Has(file.Id, linked)) links.Add(old.FileId[file.Id]);
                    CheckLink(file.Id);
                    changed.Add(t.Parent[file.Id]);
                }

                if (unlinked != null)
                    foreach (int id in unlinked)
                    {
                        if (old.Has(id, NodeFlags.HardLink)) t.HardLinkCount--;
                        if (t.FileId != null) links.Add(old.FileId[id]);
                        t.Flags[id] &= ~linked;
                    }
                bool directoryChange = deadParents != null;
                if (deadParents != null) foreach (int parent in deadParents) t.ChildCount[parent] = 0;
                foreach (int id in released)
                {
                    stop.ThrowIfCancellationRequested();
                    if (old.Has(id, NodeFlags.Denied)) t.DeniedCount--;
                    if (old.Has(id, NodeFlags.HardLink)) t.HardLinkCount--;
                    if (t.FileId != null && old.Has(id, linked)) links.Add(old.FileId[id]);
                    t.Flags[id] &= NodeFlags.Directory;
                    if (t.IsDir(id))
                    {
                        t.ChildCount[id] = 0;
                        directoryChange = true;
                    }
                    if (id < space.First) continue;
                    t.NameStart[id] = t.NameLen[id] = 0;
                    t.Parent[id] = -1;
                }

                void WriteName(int id, byte* narrow, char* other, int start, ushort len)
                {
                    if (start >= 0)
                    {
                        if (space.Names > names - len) throw new ChangedException();
                        t.NameStart[id] = space.Names;
                        NativeArray<byte>.CopyMemory(narrow + start, t.Names.Ptr + space.Names, len);
                        space.Names += len;
                    }
                    else
                    {
                        if (space.Wide > wide - len) throw new ChangedException();
                        t.NameStart[id] = ~space.Wide;
                        NativeArray<char>.CopyMemory(other + ~start, t.WideNames.Ptr + space.Wide, 2L * len);
                        space.Wide += len;
                    }
                    t.NameLen[id] = len;
                }
                if (pack)
                {
                    space.Names = space.NameBase;
                    space.Wide = space.WideBase;
                    space.UnusedNames = space.UnusedWide = 0;
                }
                t.Names.Writable(space.Names, names - space.Names);
                t.WideNames.Writable(space.Wide, wide - space.Wide);
                if (pack)
                    for (int id = space.First; id < old.Count; id++)
                    {
                        stop.ThrowIfCancellationRequested();
                        if (t.Has(id, NodeFlags.Exists))
                            WriteName(id, old.Names.Ptr, old.WideNames.Ptr, old.NameStart[id], old.NameLen[id]);
                    }

                var chunks = t._dirIndex.ChunksBuf;
                int rank = old.DirCount;
                for (int i = 1; i < ids.Length; i++)
                {
                    int id = ids[i];
                    if (Added.Parent[i] == 0) continue;
                    stop.ThrowIfCancellationRequested();
                    WriteName(id, Added.Names.Ptr, Added.WideNames.Ptr, Added.NameStart[i], Added.NameLen[i]);
                    t.Parent[id] = ids[Added.Parent[i]];
                    t.Flags[id] = Added.Flags[i];
                    t.Size[id] = Added.Size[i];
                    t.Alloc[id] = Added.Alloc[i];
                    t.Modified[id] = Added.Modified[i];
                    if (t.FileId != null) t.FileId[id] = Added.FileId[i];
                    if (t.Has(id, NodeFlags.Denied)) t.DeniedCount++;
                    if (id < old.Count)
                    {
                        if (t.IsDir(id))
                        {
                            directoryChange = true;
                            changed.Add(id);
                        }
                        continue;
                    }
                    if ((id & 63) == 0) chunks[id >> 6] = new DirIndex.Chunk { Rank = rank };
                    if (!t.IsDir(id)) continue;
                    var chunk = chunks[id >> 6];
                    chunk.Bits |= 1UL << (id & 63);
                    chunks[id >> 6] = chunk;
                    rank++;
                }
                if (directoryChange || dirs != old.DirCount)
                {
                    t._dirOrder = null;
                    t._dirOrderCount = 0;
                }
                foreach (var pair in children)
                {
                    int dir = pair.Key, start = starts[dir];
                    t.ChildStart[dir] = start;
                    t.ChildCount[dir] = pair.Value.Count;
                    for (int k = 0; k < pair.Value.Count; k++) t.ChildList[start + k] = pair.Value[k];
                    changed.Add(dir);
                }
                if (t.FileId != null)
                {
                    for (int i = 1; i < ids.Length; i++) if (Added.Parent[i] != 0) CheckLink(ids[i]);
                    if (links.Count > 0) t.UpdateLinks(old, links, changed, stop);
                }
                t._space = space;
                if (pack || length - space.ChildBase > 2L * (n - space.First) + 1024)
                    t.PackChildren(stop);
                t.UpdateTotals(changed, stop);
                t.ReachableCount = checked(t.Files[t.Root] + t.Dirs[t.Root] + 1);
                t.ChildListLength = t.ReachableCount - 1;
                return t;
            }
        }

        FileTree Snapshot(int n, int dirs, int length, int names, int wide)
        {
            CompactLongs Copy(CompactLongs source, int count)
            {
                long[] high = null;
                if (source.HiCount != 0)
                {
                    high = new long[source.HiCount];
                    Array.Copy(source.Hi, high, high.Length);
                }
                return CompactLongs.FromRaw(source.LoBuf.Snapshot(count), high);
            }
            var t = new FileTree
            {
                Root = Root, RootPath = RootPath, Count = n, Metric = Metric, RecentDays = RecentDays,
                RecentCutoff = RecentCutoff, VolumeTotalBytes = VolumeTotalBytes, VolumeFreeBytes = VolumeFreeBytes,
                OrphanCount = OrphanCount, DeniedCount = DeniedCount,
                HardLinkCount = HardLinkCount, HardLinkDuplicateBytes = HardLinkDuplicateBytes, Version = 1,
                Parent = Parent.Snapshot(n), Flags = CompactFlags.FromRaw(Flags.LoBuf.Snapshot(n),
                    Flags.JunctionBuf?.Snapshot((n + 31) >> 5)),
                Size = Copy(Size, n), Alloc = Copy(Alloc, n), Modified = Modified.Snapshot(n),
                NameStart = NameStart.Snapshot(n), NameLen = CompactLengths.FromRaw(NameLen.LoBuf.Snapshot(n),
                    NameLen.Overflow == null ? null : new Dictionary<int, ushort>(NameLen.Overflow)),
                Names = Names.Snapshot(Math.Max(Names.Length, names)), WideNames = WideNames.Snapshot(Math.Max(WideNames.Length, wide)),
                FileId = FileId == null ? null : CompactFileIds.FromRaw(FileId.LoBuf.Snapshot(n), FileId.SeqBuf.Snapshot(n),
                    FileId.Overflow == null ? null : new Dictionary<int, long>(FileId.Overflow)),
                ChildList = ChildList.Snapshot(Math.Max(length, ChildList.Length)), _childExtent = length,
                _dirOrder = _dirOrder, _dirOrderCount = _dirOrderCount, _hasDeleted = _hasDeleted
            };
            t.AttachDirMaps(new DirIndex(_dirIndex.ChunksBuf.Snapshot((n + 63) >> 6), n, dirs),
                _dirFiles.Snapshot(dirs), _dirDirs.Snapshot(dirs), _dirChildStart.Snapshot(dirs),
                _dirChildCount.Snapshot(dirs), Copy(_dirRecent, dirs));
            return t;
        }

        // A file-only change reuses the immutable traversal. A folder can be added
        // anywhere, so derive breadth-first order only for readers that need it.
        // Walk the directory bits in reverse to link siblings in ascending ID order.
        NativeArray<int> DirectoryOrder
        {
            get
            {
                if (Volatile.Read(ref _dirOrder) != null) return _dirOrder;
                lock (_dirIndex)
                {
                    if (_dirOrder != null) return _dirOrder;
                    var order = NativeArray<int>.Allocate(DirCount);
                    using var heads = new NativeScratch<int>(DirCount);
                    using var next = new NativeScratch<int>(DirCount);
                    var index = _dirIndex;
                    for (int c = index.ChunksBuf.Length - 1; c >= 0; c--)
                    {
                        var chunk = index.Chunks[c];
                        if (chunk.Bits == 0) continue;
                        int rank = chunk.Rank + DirIndex.PopCount64(chunk.Bits);
                        for (int bit = 63; bit >= 0; bit--)
                        {
                            if ((chunk.Bits & (1UL << bit)) == 0) continue;
                            int id = (c << 6) + bit;
                            rank--;
                            if (id == Root || !Has(id, NodeFlags.Exists) || Has(id, NodeFlags.Deleted)) continue;
                            int parent = Parent[id];
                            if ((uint)parent >= Count) continue;
                            int slot = index.SlotOf(parent);
                            if (slot < 0) continue;
                            next.Ptr[rank] = heads.Ptr[slot];
                            heads.Ptr[slot] = id + 1;
                        }
                    }
                    int tail = 0;
                    if (IsDir(Root)) order[tail++] = Root;
                    for (int i = 0; i < tail; i++)
                    {
                        int link = heads.Ptr[index.DirSlotOf(order[i])];
                        while (link != 0)
                        {
                            order[tail++] = link - 1;
                            link = next.Ptr[index.DirSlotOf(link - 1)];
                        }
                    }
                    _dirOrderCount = tail;
                    Volatile.Write(ref _dirOrder, order);
                    return order;
                }
            }
        }

        void UpdateTotals(HashSet<int> changed, CancellationToken stop)
        {
            var levels = new Dictionary<int, int>();
            foreach (int dir in changed)
            {
                int depth = 0;
                for (int v = dir; v != Root; v = Parent[v]) depth++;
                for (int v = dir; v >= 0 && !levels.ContainsKey(v); v = Parent[v])
                {
                    levels.Add(v, depth--);
                    if (v == Root) break;
                }
            }
            long latest = (DateTime.UtcNow + Format.ClockError).ToFileTimeUtc();
            int[] wide = null, spare = null;
            foreach (int dir in levels.Keys.OrderByDescending(id => levels[id]))
            {
                stop.ThrowIfCancellationRequested();
                int slot = _dirIndex.DirSlotOf(dir);
                int start = _dirChildStart[slot], count = _dirChildCount[slot];
                long own = Modified[dir], modified = own <= latest ? own : 0;
                Totals sum = default;
                bool sorted = true;
                long last = long.MaxValue;
                for (int i = start; i < start + count; i++)
                {
                    int id = ChildList[i];
                    sum.Size += Size[id];
                    sum.Alloc += Alloc[id];
                    sum.Recent += Recent[id];
                    if (IsDir(id)) { sum.Files += Files[id]; sum.Dirs += Dirs[id] + 1; }
                    else sum.Files++;
                    long date = Modified[id];
                    if (date > modified && date <= latest) modified = date;
                    long key = MetricOf(id);
                    if (key > last) sorted = false;
                    last = key;
                }
                Size[dir] = sum.Size;
                Alloc[dir] = sum.Alloc;
                Modified[dir] = modified != 0 ? modified : own;
                _dirRecent[slot] = sum.Recent;
                _dirFiles[slot] = (int)sum.Files;
                _dirDirs[slot] = (int)sum.Dirs;
                if (sorted) continue;
                ChildList.Writable(start, count);
                if (count >= WideFolder) OrderWide(start, count, MetricArray, ref wide, ref spare);
                else
                {
                    var keys = new long[count];
                    var items = new int[count];
                    ChildList.CopyTo(start, items, 0, count);
                    for (int i = 0; i < count; i++) keys[i] = -MetricOf(items[i]);
                    Array.Sort(keys, items);
                    ChildList.CopyFrom(items, 0, start, count);
                }
            }
        }
    }
}
